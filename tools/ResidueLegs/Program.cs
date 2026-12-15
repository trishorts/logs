// Measures what happens inside one gene when a UniProt entry's sequence is aligned to its gene's Ensembl tree protein
// (leg 1 / leg 3 of DEF-RESIDUE-CORRESPONDENCE), and when an isoform entry is aligned to its canonical entry.
//   dotnet run --project tools/ResidueLegs -c Release -- <out.json> <trees.txt.gz> <alignment.aa.fasta.gz> \
//        <species>=<genes.tsv.gz>,<uniprot-xref.tsv.gz>,<db.xml>[,<db.xml>...] ...
// Entries only: variants are not applied. Genes are DEF-GENE-RESOLUTION v2's default view (agrees or silent).
using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Diagnostics;
using System.Security.Cryptography; using System.Text.Json; using System.Threading.Tasks;
using Omics.SequenceAlignment; using Proteomics; using UsefulProteomicsDatabases; using UsefulProteomicsDatabases.Ensembl;

var clock = Stopwatch.StartNew();
string outJson = args[0];
var specs = args.Skip(3).Select(a => a.Split('=', 2)).Select(p => (Species: p[0], Files: p[1].Split(','))).ToList();
var sets = specs.ToDictionary(s => s.Species, s => EnsemblGeneSetReader.Load(s.Files[0]));
var trees = ComparaGeneTreeContent.Load(args[1], sets.Values);
var msa = ComparaGeneTreeAlignment.Load(args[2], trees);
Console.WriteLine($"{msa.Count} tree proteins, {clock.Elapsed.TotalSeconds:F0} s");
var aligner = new PairwiseAligner(maxCells: 2_000_000_000);
const long DefaultCells = 200_000_000;

static string Sha(string path) { using var s = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant(); }

// For an alignment of two sequences of one gene: gaps, differing pairs, and identical pairs by the length of the
// ungapped run of identical pairs they sit in. A short run inside a diverged stretch is where a match is chance.
static (long Gap, long Differ, long[] ByRun) Legs(PairwiseAlignment a)
{
    var byRun = new long[22]; long gap = 0, differ = 0; int run = 0, lastT = -1;
    void Close() { if (run > 0) byRun[Math.Min(run, 21)] += run; run = 0; }
    for (int i = 1; i <= a.Source.Length; i++)
    {
        if (!a.TryMapSourceToTarget(i, out int t)) { gap++; Close(); lastT = -1; continue; }
        if (a.Source[i - 1] != a.Target[t - 1]) { differ++; Close(); lastT = t; continue; }
        if (run > 0 && t != lastT + 1) Close();
        run++; lastT = t;
    }
    Close();
    return (gap, differ, byRun);
}

var report = new Dictionary<string, object> { ["aligner"] = aligner.Id, ["msa_sha256"] = msa.SourceSha256, ["view"] = "agrees or silent (DEF-GENE-RESOLUTION v2 default)" };
foreach (var (species, files) in specs)
{
    var resolver = new EnsemblGeneResolver(sets[species], EnsemblXrefTable.Load(files[1]));
    var genesOfKey = new Dictionary<(string, string), Dictionary<string, SortedSet<string>>>();
    var seqOf = new Dictionary<(string, string), string>();
    var keysOfAccession = new Dictionary<string, HashSet<(string, string)>>();
    var dbs = new List<object>();
    foreach (string xml in files.Skip(2))
    {
        string sha = Sha(xml);
        var proteins = ProteinDbLoader.LoadProteinXML(xml, true, DecoyType.None, null, false, null, out _)
            .Where(p => p.AppliedSequenceVariations.Count == 0).ToList();
        foreach (var p in proteins)
        {
            var key = (p.Accession, p.BaseSequence);
            seqOf[key] = p.BaseSequence;
            if (!genesOfKey.TryGetValue(key, out var byDb)) genesOfKey[key] = byDb = new();
            byDb[Path.GetFileName(xml)] = new SortedSet<string>(resolver.Resolve(p, sha)
                .Where(r => r.EnsemblXrefAgreement is EnsemblXrefAgreement.Agrees or EnsemblXrefAgreement.Silent)
                .Select(r => r.GeneId), StringComparer.Ordinal);
            if (!keysOfAccession.TryGetValue(p.Accession, out var ks)) keysOfAccession[p.Accession] = ks = new();
            ks.Add(key);
        }
        dbs.Add(new { file = Path.GetFileName(xml), sha256 = sha, entries = proteins.Count });
        Console.WriteLine($"{species} {Path.GetFileName(xml)}: {proteins.Count} entries, {clock.Elapsed.TotalSeconds:F0} s");
    }

    var differing = genesOfKey.Where(kv => kv.Value.Values.Select(g => string.Join(",", g)).Distinct().Count() > 1).ToList();

    var pairs = genesOfKey.SelectMany(kv => kv.Value.Values.SelectMany(g => g).Distinct().Select(g => (Key: kv.Key, Gene: g)))
        .Select(x => (x.Key, x.Gene, Member: trees.TryGetMember(x.Gene, out var m) ? m : null)).ToList();
    var treed = pairs.Where(p => p.Member != null).Select(p => (p.Key, p.Gene, Ens: msa.TryGetProtein(p.Member.CanonicalProteinId, out var e) ? e.Sequence : throw new InvalidDataException(p.Member.CanonicalProteinId))).ToList();
    var unequal = treed.Where(p => p.Ens != seqOf[p.Key]).ToList();
    long big = unequal.Count(p => (long)(p.Ens.Length + 1) * (seqOf[p.Key].Length + 1) > DefaultCells);
    var bigNames = unequal.Where(p => (long)(p.Ens.Length + 1) * (seqOf[p.Key].Length + 1) > DefaultCells).Select(p => $"{p.Key.Item1} ({seqOf[p.Key].Length} x {p.Ens.Length})").ToList();

    (long Gap, long Differ, long[] ByRun, List<(string, double)> Low) Sum(IEnumerable<(string Name, string A, string B)> todo)
    {
        long gap = 0, differ = 0; var byRun = new long[22]; var low = new List<(string, double)>(); object gate = new();
        Parallel.ForEach(todo, new ParallelOptions { MaxDegreeOfParallelism = 12 }, x =>
        {
            var a = aligner.Align(x.A, x.B); var l = Legs(a);
            lock (gate) { gap += l.Gap; differ += l.Differ; for (int i = 0; i < 22; i++) byRun[i] += l.ByRun[i];
                double frac = (double)a.Identical / Math.Min(x.A.Length, x.B.Length); if (frac < 0.5) low.Add((x.Name, Math.Round(frac, 3))); }
        });
        return (gap, differ, byRun, low);
    }

    var leg1 = Sum(unequal.Select(p => ($"{p.Key.Item1}~{p.Gene}", seqOf[p.Key], p.Ens)));
    Console.WriteLine($"{species} leg 1: {treed.Count} pairs, {unequal.Count} unequal, {clock.Elapsed.TotalSeconds:F0} s");

    var isoforms = genesOfKey.Keys.Where(k => k.Item1.Contains('-')).ToList();
    var noCanonical = isoforms.Where(k => !keysOfAccession.ContainsKey(k.Item1.Split('-')[0])).Select(k => k.Item1).Distinct().ToList();
    var isoPairs = isoforms.SelectMany(k => keysOfAccession.TryGetValue(k.Item1.Split('-')[0], out var c) ? c.Select(x => (k.Item1, k.Item2, x.Item2)) : Enumerable.Empty<(string, string, string)>()).ToList();
    var iso = Sum(isoPairs.Where(x => x.Item2 != x.Item3));

    object Show((long Gap, long Differ, long[] ByRun, List<(string, double)> Low) s) => new
    {
        residues_facing_gap = s.Gap, residues_paired_but_different = s.Differ,
        identical_residues_by_run_length = Enumerable.Range(1, 21).ToDictionary(i => i == 21 ? "21+" : i.ToString(), i => s.ByRun[i]),
        pairs_under_half_identical = s.Low.OrderBy(x => x.Item2).Select(x => $"{x.Item1} {x.Item2}").ToList()
    };
    report[species] = new
    {
        databases = dbs, keys = genesOfKey.Count, accessions = keysOfAccession.Count,
        accessions_with_several_sequences = keysOfAccession.Count(kv => kv.Value.Count > 1),
        keys_whose_genes_differ_between_databases = differing.Select(kv => kv.Key.Item1 + ": " + string.Join(" | ", kv.Value.Select(d => $"{d.Key}=[{string.Join(",", d.Value)}]"))).ToList(),
        keys_without_a_gene = genesOfKey.Count(kv => kv.Value.Values.All(g => g.Count == 0)),
        entry_gene_pairs = pairs.Count, gene_in_no_tree = pairs.Count - treed.Count, entry_protein_pairs = treed.Count,
        identical_sequences = treed.Count - unequal.Count, residues_in_all_pairs = treed.Sum(p => (long)seqOf[p.Key].Length),
        residues_in_unequal_pairs = unequal.Sum(p => (long)seqOf[p.Key].Length), over_default_max_cells = bigNames,
        leg1_unequal_pairs = Show(leg1),
        isoform_entries = isoforms.Count, isoforms_without_canonical = noCanonical, isoform_pairs = isoPairs.Count,
        isoform_residues = isoPairs.Sum(x => (long)x.Item2.Length), isoform_unequal_pairs = Show(iso)
    };
}
File.WriteAllText(outJson, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }).Replace("\r\n", "\n") + "\n");
Console.WriteLine($"done in {clock.Elapsed.TotalSeconds:F0} s");
