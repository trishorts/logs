// Runs mzLib's ResidueCorrespondenceMapper over every residue of whole search databases, counts the outcomes, and checks
// them against evidence the mapper did not produce.
//   dotnet run --project tools/CheckResidueCorrespondence -c Release -- <out.json> <release> <compara dir> <gene-sets dir> \
//        <sites.tsv | -> <species>=<db.xml>[,<db.xml>...] ...
// Checks:
//   1. Compara's own percent identity of every ortholog pair, recomputed from the columns the mapper crosses.
//   2. Every mapped residue of a sample maps back to the residue it came from.
//   3. Named sites (sites.tsv: gene symbol, species, position, target species, expected target position).
// Outcomes are counted per (source residue, relationship, target entry) row, entries only (no variant proteoforms).
using System; using System.Collections.Concurrent; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq;
using System.Security.Cryptography; using System.Text.Json; using System.Threading; using System.Threading.Tasks;
using Proteomics; using UsefulProteomicsDatabases; using UsefulProteomicsDatabases.Ensembl;

var clock = Stopwatch.StartNew();
var (outJson, release, compara, geneSetsDir, sitesPath) = (args[0], args[1], args[2], args[3], args[4]);
var specs = args.Skip(5).Select(a => a.Split('=', 2)).ToDictionary(p => p[0], p => p[1].Split(','));
var species = specs.Keys.OrderBy(s => s, StringComparer.Ordinal).ToList();
static string Sha(string path) { using var s = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant(); }
static string Stem(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);
void Say(string what) => Console.WriteLine($"[{clock.Elapsed.TotalSeconds,5:F0} s] {what}");

var sets = species.ToDictionary(s => s, s => EnsemblGeneSetReader.Load(Directory.GetFiles(geneSetsDir, $"{Stem(s)}.*.{release}.genes.tsv.gz").Single()));
var trees = ComparaGeneTreeContent.Load(Path.Combine(compara, $"vertebrates.GeneTree_content.default.e{release}.txt.gz"), sets.Values);
var snapshot = OrthologySnapshot.Build(release, sets, trees, species.Select(s => ComparaHomologyDump.Load(Path.Combine(compara, $"{s}.protein_default.homologies.tsv.gz"), species)).ToList());
Say("snapshot " + OrthologySnapshotWriter.SnapshotId(snapshot));
var msa = ComparaGeneTreeAlignment.Load(Path.Combine(compara, $"Compara.{release}.protein_default.aa.fasta.gz"), trees);
Say($"alignment, {msa.Count} proteins");

var databases = new List<object>();
var proteomes = species.Select(s =>
{
    var xrefs = EnsemblXrefTable.Load(Directory.GetFiles(compara, $"{Stem(s)}.*.{release}.uniprot.tsv.gz").Single());
#if NCBI_GENES
    var resolver = new EnsemblGeneResolver(sets[s], xrefs, EnsemblXrefTable.Load(Directory.GetFiles(compara, $"{Stem(s)}.*.{release}.entrez.tsv.gz").Single()));
#else
    var resolver = new EnsemblGeneResolver(sets[s], xrefs);
#endif
    return CorrespondenceProteome.Build(s, resolver, specs[s].Select(xml =>
    {
        string sha = Sha(xml);
        var proteins = ProteinDbLoader.LoadProteinXML(xml, true, DecoyType.None, null, false, null, out _);
        databases.Add(new { species = s, file = Path.GetFileName(xml), sha256 = sha, proteins = proteins.Count, entries = proteins.Count(p => p.AppliedSequenceVariations.Count == 0) });
        return (sha, (IEnumerable<Protein>)proteins);
    }));
}).ToDictionary(p => p.Species);
foreach (var p in proteomes.Values) Say($"{p.Species}: {p.Proteins.Count} proteins, {p.Proteins.Count(x => !x.IsVariant)} entries");
var mapper = new ResidueCorrespondenceMapper(snapshot, msa, proteomes.Values);

// 1. Compara's identity, from the same columns.
var identity = new Dictionary<string, object>();
foreach (var (a, b) in snapshot.Pairs.Where(p => p.A != p.B))
{
    var off = new ConcurrentBag<(double Delta, string Id)>(); int compared = 0, noAlignment = 0;
    Parallel.ForEach(snapshot.Pair(a, b), row =>
    {
        msa.TryGetProtein(row.ProteinA, out var pa); msa.TryGetProtein(row.ProteinB, out var pb);
        if (pa.AlignmentIndex != pb.AlignmentIndex) { Interlocked.Increment(ref noAlignment); return; }
        int same = Enumerable.Range(1, pa.Sequence.Length).Count(i => msa.MapResidue(row.ProteinA, i, row.ProteinB) is { Outcome: ComparaColumnOutcome.Aligned } m && m.TargetResidue == pa.Sequence[i - 1]);
        Interlocked.Increment(ref compared);
        double da = Math.Abs(100.0 * same / pa.Sequence.Length - row.IdentityA.Value), db = Math.Abs(100.0 * same / pb.Sequence.Length - row.IdentityB.Value);
        off.Add((Math.Max(da, db), row.HomologyId));
    });
    var sorted = off.OrderByDescending(x => x.Delta).ToList();
    identity[$"{a}~{b}"] = new { compared, no_shared_alignment = noAlignment, within_0_01 = off.Count(x => x.Delta <= 0.01), within_1 = off.Count(x => x.Delta <= 1), largest = sorted.Take(5).Select(x => $"{x.Id}: {x.Delta:F3}") };
    Say($"identity {a}~{b}: {JsonSerializer.Serialize(identity[$"{a}~{b}"])}");
}

// 4. Why a target gene has no entry: no database holds the protein, or one does and nothing links it to the gene. An
// unlinked entry whose sequence IS the gene's Ensembl protein shows the second. (Counted, never used to map.)
var noEntry = new Dictionary<string, object>();
foreach (string s in species)
{
    var partners = snapshot.Pairs.Where(p => p.A != p.B && (p.A == s || p.B == s)).SelectMany(p => snapshot.Orthologs(p.A == s ? p.A : p.B, p.A == s ? p.B : p.A)).Select(r => r.GeneA).Distinct().ToList();
    var missing = partners.Where(g => proteomes[s].EntriesOfGene(g).Count == 0).ToList();
    var unlinked = proteomes[s].Proteins.Where(p => !p.IsVariant && p.GeneIds.Count == 0).ToList();
    var bySequence = unlinked.ToLookup(p => p.Sequence);
    string Tree(string g) => trees.TryGetMember(g, out var m) && msa.TryGetProtein(m.CanonicalProteinId, out var x) ? x.Sequence : null;
    var identical = missing.Where(g => Tree(g) is string q && bySequence[q].Any()).ToList();
    noEntry[s] = new
    {
        genes_with_an_ortholog = partners.Count, without_an_entry = missing.Count,
        by_biotype = missing.GroupBy(g => sets[s].TryGetGene(g, out var x) ? x.Biotype : "?").OrderByDescending(g => g.Count()).ToDictionary(g => g.Key, g => g.Count()),
        entries_without_a_gene = unlinked.Count, genes_whose_protein_is_an_unlinked_entry = identical.Count,
        examples = identical.Take(8).Select(g => (sets[s].TryGetGene(g, out var x) ? x.Symbol : "") + " " + g + " = " + string.Join(",", bySequence[Tree(g)].Select(p => p.Accession)))
    };
    Say($"no entry, {s}: {JsonSerializer.Serialize(noEntry[s])}");
}

// Every residue of every entry, and the round trip on every 101st.
var outcomes = new ConcurrentDictionary<(string From, string To, string Edge, string Outcome), long>();
long residues = 0, rows = 0, sampled = 0, returned = 0; var lost = new ConcurrentBag<string>();
Parallel.ForEach(proteomes.Values.SelectMany(p => p.Proteins).Where(p => !p.IsVariant), protein =>
{
    var local = new Dictionary<(string, string, string, string), long>(); long n = 0;
    for (int i = 1; i <= protein.Sequence.Length; i++)
    {
        foreach (var r in mapper.Map(protein, i))
        {
            n++;
            var key = (r.Species, r.TargetSpecies, ResidueCorrespondence.EdgeKindName(r.EdgeKind), ResidueCorrespondence.OutcomeName(r.Outcome));
            local[key] = local.GetValueOrDefault(key) + 1;
            if (i % 101 == 0 && r.EdgeKind == ResidueEdgeKind.Homolog && r.TargetPosition is int there)
            {
                Interlocked.Increment(ref sampled);
                var target = proteomes[r.TargetSpecies].WithAccession(r.TargetAccession).Single(t => t.SequenceSha256 == r.TargetSequenceSha256);
                if (mapper.Map(target, there, r.TargetResidue).Any(x => x.HomologyId == r.HomologyId && x.TargetAccession == r.Accession && x.TargetSequenceSha256 == r.SequenceSha256 && x.TargetPosition == i && x.Outcome == r.Outcome))
                    Interlocked.Increment(ref returned);
                else lost.Add($"{r.Accession}:{i}->{r.TargetAccession}:{there} ({r.HomologyId})");
            }
        }
    }
    foreach (var kv in local) outcomes.AddOrUpdate(kv.Key, kv.Value, (_, v) => v + kv.Value);
    Interlocked.Add(ref residues, protein.Sequence.Length); Interlocked.Add(ref rows, n);
});
Say($"{residues:N0} residues, {rows:N0} rows; round trip {returned:N0} of {sampled:N0}");

// Variant proteoforms: every residue of every variant, to its entry.
var variantOutcomes = new ConcurrentDictionary<string, long>();
Parallel.ForEach(proteomes.Values.SelectMany(p => p.Proteins).Where(p => p.IsVariant), protein =>
{
    for (int i = 1; i <= protein.Sequence.Length; i += 7)
        foreach (var r in mapper.Map(protein, i).Where(r => r.EdgeKind == ResidueEdgeKind.Variant))
            variantOutcomes.AddOrUpdate(ResidueCorrespondence.OutcomeName(r.Outcome), 1, (_, v) => v + 1);
});
Say("variants done");

var sites = new List<object>();
if (sitesPath != "-")
    foreach (var cells in File.ReadLines(sitesPath).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')))
    {
        var (symbol, from, position, to, expected) = (cells[0], cells[1], int.Parse(cells[2]), cells[3], int.Parse(cells[4]));
        foreach (var gene in sets[from].Genes.Where(g => g.Symbol == symbol))
        foreach (var entry in proteomes[from].EntriesOfGene(gene.GeneId).Where(e => !e.Accession.Contains('-')))
        foreach (var r in mapper.Map(entry, position).Where(r => r.TargetSpecies == to && r.TargetAccession?.Contains('-') != true))
            sites.Add(new { symbol, gene.GeneId, from = $"{r.Accession} {r.Residue}{r.Position}", to = $"{r.TargetAccession} {r.TargetResidue}{r.TargetPosition}", outcome = ResidueCorrespondence.OutcomeName(r.Outcome), expected, agrees = r.TargetPosition == expected });
    }
foreach (var s in sites) Console.WriteLine("  " + JsonSerializer.Serialize(s));

File.WriteAllText(outJson, JsonSerializer.Serialize(new Dictionary<string, object>
{
    ["definition"] = "logs:DEF-RESIDUE-CORRESPONDENCE v1", ["mzlib"] = typeof(ResidueCorrespondenceMapper).Assembly.GetName().Version?.ToString(),
    ["orthology_snapshot_id"] = OrthologySnapshotWriter.SnapshotId(snapshot), ["msa_sha256"] = msa.SourceSha256, ["within_gene_method"] = mapper.WithinGeneMethod,
    ["relationship_types"] = mapper.RelationshipTypes, ["databases"] = databases, ["residues"] = residues, ["rows"] = rows,
    ["outcomes"] = outcomes.GroupBy(o => $"{o.Key.From}->{o.Key.To} {o.Key.Edge}").OrderBy(g => g.Key, StringComparer.Ordinal)
        .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Value).ToDictionary(x => x.Key.Outcome, x => x.Value)),
    ["variant_edge_outcomes_every_7th_residue"] = variantOutcomes.OrderByDescending(x => x.Value).ToDictionary(x => x.Key, x => x.Value),
    ["compara_identity"] = identity, ["round_trip"] = new { sampled, returned, lost = lost.OrderBy(x => x, StringComparer.Ordinal).Take(20) }, ["named_sites"] = sites, ["target_genes_without_an_entry"] = noEntry,
}, new JsonSerializerOptions { WriteIndented = true }).Replace("\r\n", "\n") + "\n");
Say("wrote " + outJson);
