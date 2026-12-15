// Writes the residue-correspondence table: every residue of every entry, or only the sites given.
//   dotnet run --project tools/BuildResidueCorrespondence -c Release -- <out dir> <release> <compara dir> <gene-sets dir> \
//        <sites.tsv | -> <species>=<db.xml>[,<db.xml>...] ...
// sites.tsv: species, accession, position and, optionally, residue; tab-separated, '#' starts a comment.
// In Git Bash, set MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*' first: it rewrites Windows paths inside comma-joined arguments.
using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using System.Security.Cryptography;
using Proteomics; using UsefulProteomicsDatabases; using UsefulProteomicsDatabases.Ensembl;

var clock = Stopwatch.StartNew();
var (outDir, release, compara, setsDir, sitesPath) = (args[0], args[1], args[2], args[3], args[4]);
var specs = args.Skip(5).Select(a => a.Split('=', 2)).ToDictionary(p => p[0], p => p[1].Split(','));
var species = specs.Keys.OrderBy(s => s, StringComparer.Ordinal).ToList();
static string Sha(string path) { using var s = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant(); }
static string Stem(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);
void Say(string what) => Console.WriteLine($"[{clock.Elapsed.TotalSeconds,5:F0} s] {what}");

var sets = species.ToDictionary(s => s, s => EnsemblGeneSetReader.Load(Directory.GetFiles(setsDir, $"{Stem(s)}.*.{release}.genes.tsv.gz").Single()));
var trees = ComparaGeneTreeContent.Load(Path.Combine(compara, $"vertebrates.GeneTree_content.default.e{release}.txt.gz"), sets.Values);
var snapshot = OrthologySnapshot.Build(release, sets, trees, species.Select(s => ComparaHomologyDump.Load(Path.Combine(compara, $"{s}.protein_default.homologies.tsv.gz"), species)).ToList());
var msa = ComparaGeneTreeAlignment.Load(Path.Combine(compara, $"Compara.{release}.protein_default.aa.fasta.gz"), trees);
Say($"snapshot and alignment read ({msa.Count} proteins)");
var proteomes = species.Select(s => CorrespondenceProteome.Build(s,
    new EnsemblGeneResolver(sets[s], EnsemblXrefTable.Load(Directory.GetFiles(compara, $"{Stem(s)}.*.{release}.uniprot.tsv.gz").Single())),
    specs[s].Select(xml => (Sha(xml), (IEnumerable<Protein>)ProteinDbLoader.LoadProteinXML(xml, true, DecoyType.None, null, false, null, out _))))).ToList();
Say("proteomes read: " + string.Join(", ", proteomes.Select(p => $"{p.Species} {p.Proteins.Count(x => !x.IsVariant)} entries")));

var sites = sitesPath == "-" ? null : File.ReadLines(sitesPath).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t'))
    .Select(c => new ResidueSite(c[0], c[1], int.Parse(c[2]), c.Length > 3 && c[3].Length == 1 ? c[3][0] : null)).ToList();
var written = await ResidueCorrespondenceWriter.WriteAsync(new ResidueCorrespondenceMapper(snapshot, msa, proteomes), outDir, sites);
Say($"table {written.TableId[..16]}: {written.Files.Sum(f => f.Rows):N0} rows, {written.Files.Sum(f => f.Bytes):N0} bytes");
foreach (var f in written.Files) Console.WriteLine($"  {f.Path,-55} {f.Rows,12:N0} rows {f.Bytes,14:N0} bytes");
Say($"peak memory {Process.GetCurrentProcess().PeakWorkingSet64 / 1e9:F1} GB");
