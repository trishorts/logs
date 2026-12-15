// Can a UniProt entry that nothing links to an Ensembl gene be linked through the ids it does carry?
//   UniProt entry --GeneID--> NCBI gene --Ensembl's entrez xref--> Ensembl gene
//   UniProt entry --RefSeq--> NP_/XP_   --Ensembl's refseq xref--> Ensembl gene
// No gene symbol is used. Two measurements per species, entries only (no variant proteoforms):
//   calibration: entries whose gene BOTH UniProt and Ensembl's uniprot xref agree on. How often does each route give that gene?
//   recovery:    entries with no gene in DEF-GENE-RESOLUTION v2's default view. What does each route give, and does the
//                entry's sequence resemble that gene's Ensembl tree protein?
//   resolver:    mzLib's own EnsemblGeneResolver with and without Ensembl's NCBI Gene table.
//   dotnet run --project tools/GeneIdBridge -c Release -- <out.json> <release> <compara dir> <gene-sets dir> <species>=<db.xml> ...
using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Text.Json; using System.Security.Cryptography; using System.Threading.Tasks;
using Omics.SequenceAlignment; using Proteomics; using UsefulProteomicsDatabases; using UsefulProteomicsDatabases.Ensembl;

var (outJson, release, compara, setsDir) = (args[0], args[1], args[2], args[3]);
var specs = args.Skip(4).Select(a => a.Split('=', 2)).ToDictionary(p => p[0], p => p[1]);
static string Stem(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);
static string Sha(string path) { using var s = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant(); }
string Xref(string s, string kind) => Directory.GetFiles(compara, $"{Stem(s)}.*.{release}.{kind}.tsv.gz").Single();

var sets = specs.Keys.ToDictionary(s => s, s => EnsemblGeneSetReader.Load(Directory.GetFiles(setsDir, $"{Stem(s)}.*.{release}.genes.tsv.gz").Single()));
var trees = ComparaGeneTreeContent.Load(Path.Combine(compara, $"vertebrates.GeneTree_content.default.e{release}.txt.gz"), sets.Values);
var msa = ComparaGeneTreeAlignment.Load(Path.Combine(compara, $"Compara.{release}.protein_default.aa.fasta.gz"), trees);
var snapshot = OrthologySnapshot.Build(release, sets, trees, specs.Keys.Select(s => ComparaHomologyDump.Load(Path.Combine(compara, $"{s}.protein_default.homologies.tsv.gz"), specs.Keys)).ToList());
var aligner = new PairwiseAligner(maxCells: Array.MaxLength);
var report = new Dictionary<string, object> { ["release"] = release };

foreach (var (species, xml) in specs)
{
    var set = sets[species];
    var entrez = EnsemblXrefTable.Load(Xref(species, "entrez")); var refseq = EnsemblXrefTable.Load(Xref(species, "refseq"));
    var resolver = new EnsemblGeneResolver(set, EnsemblXrefTable.Load(Xref(species, "uniprot")));
    string sha = Sha(xml);
    var entries = ProteinDbLoader.LoadProteinXML(xml, true, DecoyType.None, null, false, null, out _).Where(p => p.AppliedSequenceVariations.Count == 0).ToList();
    SortedSet<string> Genes(EnsemblXrefTable t, IEnumerable<string> ids) => new(ids.SelectMany(i => t.GenesFor(i)).Select(g => g.GeneId).Where(set.Contains), StringComparer.Ordinal);
    static IEnumerable<string> Ids(Protein p, string type) => p.DatabaseReferences.Where(r => r.Type == type).Select(r => r.Id);
    static string Unversioned(string id) => id.Split('.')[0];

    var rows = entries.Select(p =>
    {
        var res = resolver.Resolve(p, sha);
        return (P: p, Outcome: res[0].Outcome,
            Agrees: new SortedSet<string>(res.Where(r => r.EnsemblXrefAgreement == EnsemblXrefAgreement.Agrees && r.Source == EnsemblGeneResolver.SearchDatabaseSource).Select(r => r.GeneId), StringComparer.Ordinal),
            View: new SortedSet<string>(res.Where(r => r.EnsemblXrefAgreement is EnsemblXrefAgreement.Agrees or EnsemblXrefAgreement.Silent).Select(r => r.GeneId), StringComparer.Ordinal),
            HasGeneId: Ids(p, "GeneID").Any(), HasRefSeq: Ids(p, "RefSeq").Any(),
            ByGeneId: Genes(entrez, Ids(p, "GeneID")), ByRefSeq: Genes(refseq, Ids(p, "RefSeq").Select(Unversioned)));
    }).ToList();

    object Compare(IEnumerable<(SortedSet<string> Truth, SortedSet<string> Got)> pairs)
    {
        var l = pairs.ToList();
        return new { entries = l.Count, no_answer = l.Count(x => x.Got.Count == 0), same = l.Count(x => x.Got.Count > 0 && x.Got.SetEquals(x.Truth)),
            extra_genes = l.Count(x => x.Got.IsProperSupersetOf(x.Truth)), fewer_genes = l.Count(x => x.Got.Count > 0 && x.Got.IsProperSubsetOf(x.Truth)),
            overlapping = l.Count(x => x.Got.Overlaps(x.Truth) && !x.Got.IsSupersetOf(x.Truth) && !x.Got.IsSubsetOf(x.Truth)), disjoint = l.Count(x => x.Got.Count > 0 && !x.Got.Overlaps(x.Truth)) };
    }
    var known = rows.Where(r => r.Agrees.Count > 0).ToList();
    var single = known.Where(r => r.Agrees.Count == 1).ToList();

    // Identity of the entry to a gene's tree protein, over the shorter sequence.
    double? Identity(Protein p, string gene)
    {
        if (!trees.TryGetMember(gene, out var m) || !msa.TryGetProtein(m.CanonicalProteinId, out var t)) return null;
        var a = aligner.Align(p.BaseSequence, t.Sequence); return (double)a.Identical / Math.Min(p.BaseSequence.Length, t.Sequence.Length);
    }
    object Likeness(IEnumerable<(Protein P, string Gene)> pairs)
    {
        var v = pairs.AsParallel().WithDegreeOfParallelism(16).Select(x => (x.P.Accession, x.Gene, I: Identity(x.P, x.Gene))).ToList();
        var got = v.Where(x => x.I.HasValue).Select(x => x.I.Value).ToList();
        return new { pairs = v.Count, gene_in_no_tree = v.Count - got.Count, at_least_95 = got.Count(i => i >= .95), from_80_to_95 = got.Count(i => i >= .8 && i < .95), from_50_to_80 = got.Count(i => i >= .5 && i < .8), under_50 = got.Count(i => i < .5),
            lowest = v.Where(x => x.I < .5).OrderBy(x => x.I).ThenBy(x => x.Accession).Take(12).Select(x => $"{x.Accession}~{x.Gene} {x.I:F2}") };
    }

    var missing = rows.Where(r => r.View.Count == 0).ToList();
    var recovered = missing.Select(r => (r.P, r.Outcome, r.ByGeneId, r.ByRefSeq, Union: new SortedSet<string>(r.ByGeneId.Union(r.ByRefSeq), StringComparer.Ordinal))).ToList();

    var partnered = snapshot.Pairs.Where(p => p.A != p.B && (p.A == species || p.B == species)).SelectMany(p => snapshot.Orthologs(species, p.A == species ? p.B : p.A)).Select(r => r.GeneA).ToHashSet();
    var covered = rows.SelectMany(r => r.View).ToHashSet(); var entryless = partnered.Where(g => !covered.Contains(g)).ToHashSet();
    int Fills(Func<(Protein P, GeneResolutionOutcome Outcome, SortedSet<string> ByGeneId, SortedSet<string> ByRefSeq, SortedSet<string> Union), IEnumerable<string>> f) => recovered.SelectMany(f).Where(entryless.Contains).Distinct().Count();

    // The resolver itself (mzLib's EnsemblGeneResolver with its ncbiGenes table), not this file's re-derivation of it.
    var withNcbi = new EnsemblGeneResolver(set, resolver.Xrefs, entrez);
    var before = entries.SelectMany(p => resolver.Resolve(p, sha)).ToList(); var after = entries.SelectMany(p => withNcbi.Resolve(p, sha)).ToList();
    var addedRows = after.Where(r => r.Source == EnsemblGeneResolver.NcbiGeneSource).ToList();
    static bool InView(GeneResolution r) => r.EnsemblXrefAgreement is EnsemblXrefAgreement.Agrees or EnsemblXrefAgreement.Silent;
    var expected = recovered.Where(r => known.All(k => k.P != r.P)).SelectMany(r => r.ByGeneId.Select(g => (r.P.Accession, g))).ToHashSet();
    var resolverReport = new
    {
        rows_before = before.Count, rows_after = after.Count, rows_added = addedRows.Count,
        every_other_row_unchanged = after.Where(r => r.Source != EnsemblGeneResolver.NcbiGeneSource).Select(r => r with { NcbiGeneXrefSha256 = null }).SequenceEqual(before),
        entries_added = addedRows.Select(r => r.Accession).Distinct().Count(), entries_added_with_several_genes = addedRows.GroupBy(r => r.Accession).Count(g => g.Count() > 1),
        added_by_agreement = addedRows.GroupBy(r => GeneResolutionTsv.AgreementName(r.EnsemblXrefAgreement)).ToDictionary(g => g.Key, g => g.Count()),
        disagreeing = addedRows.Where(r => !InView(r)).Take(8).Select(r => $"{r.Accession} {r.Outcome} {r.GeneId} {r.GeneSymbol}; Ensembl's xref: {string.Join(",", resolver.Xrefs.GenesFor(r.EntryAccession).Select(g => g.GeneId).Take(4))}"),
        entries_in_default_view_before = before.Where(InView).Select(r => r.Accession).Distinct().Count(), entries_in_default_view_after = after.Where(InView).Select(r => r.Accession).Distinct().Count(),
        rows_match_this_tools_own_derivation = addedRows.Where(InView).All(r => expected.Contains((r.Accession, r.GeneId))),
        gsk3b = addedRows.Where(r => r.Accession == "P18266").Select(r => $"{r.GeneId} {r.GeneSymbol} through NCBI Gene {r.NcbiGeneId}"),
    };

    report[species] = new
    {
        resolver = resolverReport,
        database = Path.GetFileName(xml), sha256 = sha, entries = rows.Count,
        calibration = new
        {
            known_entries = known.Count,
            gene_id = Compare(known.Select(r => (r.Agrees, r.ByGeneId))), refseq = Compare(known.Select(r => (r.Agrees, r.ByRefSeq))),
            both_routes_agree = Compare(known.Where(r => r.ByGeneId.Count > 0 && r.ByGeneId.SetEquals(r.ByRefSeq)).Select(r => (r.Agrees, r.ByGeneId))),
            gene_id_one_gene = Compare(known.Where(r => r.ByGeneId.Count == 1).Select(r => (r.Agrees, r.ByGeneId))),
            gene_id_disjoint_examples = known.Where(r => r.ByGeneId.Count > 0 && !r.ByGeneId.Overlaps(r.Agrees)).Take(10).Select(r => $"{r.P.Accession}: known {string.Join(",", r.Agrees)}; by GeneID {string.Join(",", r.ByGeneId)}"),
            likeness_of_known_links = Likeness(single.Select(r => (r.P, r.Agrees.First()))),
        },
        recovery = new
        {
            without_a_gene = missing.Count, by_outcome = missing.GroupBy(r => r.Outcome.ToString()).ToDictionary(g => g.Key, g => g.Count()),
            carry_a_gene_id = missing.Count(r => r.HasGeneId), carry_a_refseq_id = missing.Count(r => r.HasRefSeq),
            gene_id_gives_one_gene = recovered.Count(r => r.ByGeneId.Count == 1), gene_id_gives_several = recovered.Count(r => r.ByGeneId.Count > 1),
            refseq_gives_one_gene = recovered.Count(r => r.ByRefSeq.Count == 1), refseq_gives_several = recovered.Count(r => r.ByRefSeq.Count > 1),
            either = recovered.Count(r => r.Union.Count > 0), only_gene_id = recovered.Count(r => r.ByGeneId.Count > 0 && r.ByRefSeq.Count == 0), only_refseq = recovered.Count(r => r.ByGeneId.Count == 0 && r.ByRefSeq.Count > 0),
            both_same = recovered.Count(r => r.ByGeneId.Count > 0 && r.ByGeneId.SetEquals(r.ByRefSeq)), both_overlap = recovered.Count(r => r.ByGeneId.Overlaps(r.ByRefSeq) && !r.ByGeneId.SetEquals(r.ByRefSeq)),
            both_conflict = recovered.Count(r => r.ByGeneId.Count > 0 && r.ByRefSeq.Count > 0 && !r.ByGeneId.Overlaps(r.ByRefSeq)),
            likeness_gene_id = Likeness(recovered.SelectMany(r => r.ByGeneId.Select(g => (r.P, g)))), likeness_refseq = Likeness(recovered.SelectMany(r => r.ByRefSeq.Select(g => (r.P, g)))),
            ortholog_genes_without_an_entry = entryless.Count, of_which_gene_id_fills = Fills(r => r.ByGeneId), of_which_refseq_fills = Fills(r => r.ByRefSeq), of_which_either_fills = Fills(r => r.Union),
            gene_already_has_another_entry = recovered.Count(r => r.ByGeneId.Count > 0 && r.ByGeneId.All(covered.Contains)),
        }
    };
    Console.WriteLine(species + " " + JsonSerializer.Serialize(report[species], new JsonSerializerOptions { WriteIndented = true }));
}
File.WriteAllText(outJson, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }).Replace("\r\n", "\n") + "\n");
