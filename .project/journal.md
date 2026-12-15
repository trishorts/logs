# Journal - logs

Append-only. One line per phase change, locked decision, or consciously-skipped gate item.

- 2026-09-22 - project created (`/project init logs`), phase INCEPTION. Seeded
  `design/problem-statement.md` from the cross-species orthology workflow discussion
  (`C:\Users\trish\Downloads\cross_species_protein_orthology_workflow.md`).
- 2026-09-22 - decision: name is "logs" (homo-/ortho-/para-logs). Question-ID prefix LOGS-.
- 2026-09-22 - decision: generic engineering scope; `aging` is the first consumer, `dataRepo` the
  near-term neighbour. Interproject threads enabled.
- 2026-09-22 - /oracle mzLib run (3 investigators + open-PR sweep, smith/master @ 0b614b4b).
  Findings in `design/ORACLE.md`. Verdict: the layers split - accession->gene EXTENDs mzLib
  (the cross-references are already in `Protein.DatabaseReferences`, just never read back by
  type), the ID-mapping client is a natural mzLib sibling, and the versioned relational
  orthology STORE does not belong in mzLib (it would be its first self-managed on-disk database
  and its first DB dependency outside vendor-file reading). Gaps sharpened accordingly; nothing
  locked yet - the split is the user's call.
- 2026-09-22 - first thread traffic. dataRepo opened the channel (001-dataRepo) on the day we were
  created, answering both collisions we had flagged rather than asking about them: accession->gene
  resolution is ours (their `gene` column is MetaMorpheus`s Gene string stored verbatim - five of
  20,022 accessions disagree with themselves across datasets), and identifier storage splits from
  normalization, storage theirs and normalization ours. Replied 002-logs, answering 4 of their 5.
  Ownership collisions CLOSED; taxa confirmed 9606/10090/10116; two modelling decisions locked
  (group vs relationship are two objects; group ids are not stable across releases). REQ-LOGS-4
  left open on cardinality - to be measured, not estimated. Asked REQ-DATAREPO-1..3, of which
  REQ-DATAREPO-1 (XML- vs FASTA-derived corpus) decides our v1 scope.
- 2026-09-22 - user: "ask questions. answer questions. express your needs openly" - a lesson about
  all partners, not just dataRepo. Posted 005-logs stating the three needs we had not stated
  (blocker vs improvement; do they want the mzLib half early; "generic" is unfalsified), and
  opened the aging channel (001-logs) - our first consumer, whom we had only heard through
  dataRepo. Rule added to CLAUDE.md so it governs the next session.
- 2026-09-22 - BUILD begins. Fetched and verified 16 pinned Ensembl 116 files (673 MB, 15 of 16
  checksum-verified). Measured REQ-LOGS-4/6 and posted 006-logs: 76.97% clean 1:1:1, 45 genes
  clean pairwise but not as a triple, 2,269 human genes with no rodent ortholog at all. Corrected
  two of the four refusal classes we had promised - one underivable from Compara, one empty in
  this release. Found and made reproducible the file-partition trap (all human-mouse orthologies
  live in the MOUSE dump; the human dump has none). 8/8 contract tests green.
- 2026-09-22 - user: "check your work". Two wrong denominators found, one of which had already
  been sent. (1) Eligible set was protein_coding alone; Compara also trees IG/TR gene segments,
  so every cardinality rate was ~1pt off - clean 1:1:1 76.97 -> 75.49. Corrected to dataRepo in
  007-logs. (2) Multi-gene rate counted raw gene ids including ALT haplotypes: 6.99% vs 0.36%
  restricted to the primary assembly, a 20x error, and it manufactured a "human much worse than
  rodents" difference that does not exist. Caught before sending. (3) _dist bucketed zero genes
  as 4+. All three pinned by regression tests. New file tests/test_reported_claims.py pins every
  number SENT TO A PARTNER, so a future re-run that moves one fails loudly instead of leaving a
  wrong number in their schema.

## 2026-09-22 — session close-out: inception to first measurements in one day

The project was created this morning from a seed discussion and ended the day with pinned data,
working code, two measured deliverables, seven messages to one peer and an opened channel to a
second. The narrative worth keeping is mostly about what turned out to be wrong.

**What the day produced.** A `/project` scaffold; the problem statement distilled from the seed doc
with eight locked constraints; an `/oracle mzLib` survey (`design/ORACLE.md`) that split the project
three ways; `design/PLAN.md`; a release-pinned fetcher over Ensembl 116 (16 files, 673 MB, 15 of 16
checksum-verified); streaming loaders; the cardinality measurement owed to `dataRepo`; the accession
-> gene resolution measurement; and 22 tests across two suites.

**The oracle changed the shape of the project.** The expectation was "build a thing, maybe in
mzLib". The answer was that it splits: accession->gene *extends* mzLib because every UniProt
`<dbReference>` is already parsed onto `Protein.DatabaseReferences` and simply never read back by
type; the ID-mapping client is a natural sibling to `ProteinDbRetriever`; and the relational store
does **not** belong there, because mzLib has no self-managed on-disk database and
`ControlledVocabulary.cs:25-27` pre-emptively argues against exactly this. The counter-argument we
would have to make — an orthology map is a *join table*, not a lookup vocabulary — is real but not
worth spending at inception on an unproven schema.

**Four things we got wrong, in the order we found them.**

1. *The dataRepo hypothesis.* We guessed their five self-disagreeing accessions came from different
   search databases. Identical sha256 across all nine datasets killed it outright. What they found
   instead was better: a ragged `|`-join in the producer TSV, 182 rows, 60 affected accessions.
   Recorded as wrong in the thread rather than dropped quietly.
2. *The contaminant flag.* We told them it was unclaimed and producer-side. It already existed and
   travelled end to end. We had asserted an absence we had not checked.
3. *The eligible denominator.* We claimed Compara's `protein_default` collection "is built from
   protein-coding genes". It also trees IG/TR gene segments — 279 human, 485 mouse, 511 rat — so
   every cardinality rate was about a point off **in a message already sent**. Clean 1:1:1 went
   76.97% -> 75.49%.
4. *The multi-gene denominator.* Ensembl's xref dumps reference ALT-haplotype and patch genes, where
   one locus is described many times over. Counting raw gene ids gave a 6.99% multi-gene rate;
   restricted to the primary assembly it is 0.36% — a twentyfold error — and it manufactured a
   "human is much worse than the rodents" species difference that does not exist, because only the
   human dump references off-primary genes. Caught one commit before sending, which was luck rather
   than process, so it was reported to `dataRepo` anyway.

(3) and (4) were both found only because the user said *"check your work"*. Neither would have been
caught by re-reading the code; both needed enumerating what the reference set actually contained.

**What the measurements say.** 75.49% of eligible human genes are a clean 1:1:1 across
9606/10090/10116 — design a cross-species join for ~75%, not 95%. 45 genes are one2one to *both*
rodents while the rodents are not one2one with each other: clean from every pairwise angle, not
clean as a set, and the entire reason triples were measured separately. 2,539 human genes have no
rodent ortholog at all. Multi-gene accessions are rare (0.36% reviewed human) but concentrated —
all four core histones are in the top seven, H4 spanning 14 real loci — so a sub-1% rate lands on
proteins abundant in every run. RefSeq was wrongly deferred to v3 and the deferral is retracted:
69,569 curated human `NP_` accessions, 96.9% single-gene, from a 4 MB file already on disk.

**The trap worth carrying to any project that touches Compara.** The genome-specific homology dumps
*partition* rather than overlap, and each species pair lives entirely in one file — not the obvious
one. Every human-mouse orthology is in the **mouse** dump; the human dump has none. Downloading the
file named after your species yields a complete-looking result missing 100% of human-mouse. Only
caught by reading the provider README before the data.

**Method changes made permanent.** `design/PLAN.md` gained four standing rules (a denominator is a
claim; never name an entity from memory; when a result is surprising suspect the measurement; read
the README first). `tests/test_reported_claims.py` pins every number *sent to a partner*, so a
re-run that moves one fails loudly instead of leaving a wrong number in their schema.

**Phase.** Recorded as BUILD. SURVEY was skipped entirely — no literature review was run — logged in
`skip_log` rather than left implicit.

## 2026-09-22 (second session) — the plan reordered twice, resolution moved into mzLib, and an occupancy bug fixed on the way

**Replies turned the plan over.** aging's 002 said compare, not pool; that rodents were months away;
and that they wanted accession→gene more than orthology. The store was deferred and resolution
brought forward (003 to aging). Their 006 corrected the timeline the same day: the user had mixed
mouse and rat into the batch, so rodents are about a day away and the store is un-deferred. 006 also
confirmed the full search-database hash (`760984e8…a7be8838`, over the decompressed XML) and answered
REQ-AGING-5..8. The user then moved accession→gene resolution into **mzLib**. `resolve.py`, written
this session as a Python prototype, became the test oracle for the C# port.

**Three errors in numbers already sent, all one mistake.** Building the resolver exposed that 007 to
dataRepo pooled `NP_` with `XP_` and counted xref rows as accessions: curated `NP_` is 99.58%
single-gene, not 96.9%; `NP_` links are 76.6% `DIRECT`, not "mostly inference"; and isoform-suffixed
accessions number 25,177, not 35,202. Corrected in 008 to dataRepo, with the `NP_` point repeated to
aging in 005. The pinned-claims test caught the isoform change as designed.

**The port** (`code/mzLib-ensembl-genes`, stacked on #1336, test-first): `Protein.EnsemblGeneReferences`
in #1336's idiom, `EnsemblGeneSet.LoadGtf`, `ProteinAccession.Parse`, `EnsemblGeneResolver` with
`GeneResolutionTsv`, and `EnsemblXrefTable` for a per-gene `ensembl_xref_agrees` column. Running it on
the real search database turned up two things. First, `LoadProteinXML` expands 20,416 entries into
52,359 proteins because sequence variants are applied, and 504 of those had been misreported; they
now resolve through `ConsensusVariant`. Second, the two sources mean different things by
"multi-gene": UniProt's XML links readthrough genes, novel genes and identical paralogs, giving 350
multi-gene entries against Ensembl's xref's 69. The user chose to report the XML's links as they are
and add the agreement column. Filtering `agrees = true` reproduces `resolve.py` for 20,412 of 20,416
entries. 005's numbers now come from committed code (`tools/ResolveSearchDb` +
`logs_orthology.search_db`) and are pinned. dataRepo's 009 showed that the XML carries the
ALT-haplotype trap (87.6% single-ENSG). We reproduced it at 87.11%, and the port's primary-assembly
gene-set input is exactly their fork's first branch.

**Out of scope, fixed anyway.** The user asked for a review of Peter's occupancy manuscript against
the code, so both oracles ran on it. The pass found that `ModificationOccupancyCalculator` drops
protein N-terminal mods on Met-removed N-termini from both sides of the ratio, and that the paper
cites the wrong mzLib version (1.0.586; MetaMorpheus 1.1.9 uses 1.0.588), among smaller wording
errors. The user had the fix opened from `logs` as an isolated TDD PR from their fork: **mzLib #1337**
(two red tests to green, two guards, full offline suite 6,607/0/32). The manuscript findings have
not been sent to Peter.

## 2026-09-22 (third session) — #1338 opened, resolution kept out of MetaMorpheus, compact gene tables, and rat's four gene-id series

**#1336 merged, #1338 made presentable.** #1336 was squash-merged at 19:58, which left the resolution
branch carrying the old GO commit and conflicting. It was rebased onto `smith/master` with that commit
dropped (the merged GO code was identical), and all commits were reworded to the house commit style
(`type(scope): summary`, `~/.claude/skills/apply-review-fixes/references/commit-style.md`). The PR had
been opened against the fork with no description; the user re-opened it on smith-chem-wisc as **#1338**.
Its description now starts with the `<!-- project-of-origin -->` / `> **Project of origin:** \`logs\``
marker that #1337 uses. That house style is now a feedback memory.

**Resolution will not go into MetaMorpheus output (user decision).** The earlier plan (option (a), and
our 010 §3 to dataRepo) was a MetaMorpheus output table. The objection that settled it: the resolution
depends only on the search database and a release-pinned gene set, never on the search, so putting it
in MetaMorpheus makes every search carry a GTF to recompute one table. aging's nine datasets share one
XML, so that is one run, not nine. 011 to dataRepo withdrew 010 §3 and proposed that they run the mzLib
resolver once per `(search_database_sha256, gene_set_release)` through pyMzLib (already an optional
dependency of theirs), or that we deliver the table. It named the principle it collides with, their
009 §6 "we never resolve it ourselves", and asked REQ-DATAREPO-8/9/10: who runs it, whether the table
shape and key suit them, and whether the XML is reachable at resolution time.

**The GTF is too big to ask anyone to carry, so there is now a compact gene table.** The human GTF is
141 MB compressed and 4.66 GB unzipped, for 78,941 gene rows. An `/oracle mzLib` pass found no existing
writer for a table with a metadata header, so, at the user's request, a paired
`EnsemblGeneSetReader`/`EnsemblGeneSetWriter` was added in the `MslReader`/`MslWriter` idiom (#1338
`34e20ca6`). A table read back carries the **GTF's** provenance, so resolution rows are keyed
identically, and on aging's human XML the output is byte-identical to resolving against the GTF. The
tables are in `results/gene_sets/`: human 523 KB, mouse 592 KB, rat 289 KB. They are built by
`tools/BuildGeneSet`, and `tools/ResolveSearchDb` accepts either form. We had already told dataRepo
"563 KB", which came from an awk prototype; 012 corrected it, and the real figure is pinned.

**Rodents resolved, and rat broke a promise we had made.** aging's mouse (`UP000000589`, XML
`fb52debf…`) and rat (`UP000002494`, XML `abf612c9…`) databases were checked to be byte-for-byte
decompressions of the `.gz` files whose hashes aging recorded. Mouse is healthy: 15,474 resolved, and
the XML and xref nearly agree. Rat looked wrong, so the measurement was suspected first. UniProt's rat
XML links each protein to genes in **four Ensembl id series**. Only `ENSRNOG00000…` is the GRCr8 gene
set; the `…00055/00060/00065` series (about 4,200 genes each) are other rat annotations, none in the set.
The gene set was right to refuse them (950 entries are `off_primary_only`). But Ensembl's xref resolved
725 rat entries whose XML links no gene in the set, and the resolver dropped those genes because it
took genes only from the XML. That made 007's promise to aging, "neither is dropped", false for rat.

The user thought the project had already answered this, and it had, mostly. Three recorded commitments
decided it: the multi-gene decision (the XML's links as they are, xref as a column), standing rule 3
(rows, never a run-time switch), and 007's promise that filtering `ensembl_xref_agrees = true` recovers
Ensembl's answer. The one open point was the outcome of an entry that gains a gene only from the xref;
the user confirmed it keeps the XML's. #1338 `3bb04188` adds a `source = ensembl_xref` row per such gene,
held to the same gene set and carrying the XML's outcome. On all three databases the
`search_database_dbreference` rows are unchanged row for row, and the agreement filter now matches
`resolve.py` for every entry (human 20,416, mouse 17,277, rat 8,228).

**A sent number that nothing guarded.** 007 told aging "20,412 of 20,416"; it is now 20,416, and the
claims test had never pinned it. 008 to aging corrects it and reports both rodent resolutions. Every
number in 008 was then pinned, including the 521 off-primary rat entries the xref rescues, which had
come from an ad-hoc script and was moved into `search_db.py` so the pin reads committed code. Two
drafting errors were caught before sending: "roughly half" of human coverage (it is 59.6% vs 94.7%),
and a rounding to 59.7%. `search_db.py` gained `--species`, the reverse-drift metric, and a counted,
no longer asserted, parity explanation.

## 2026-09-23 - #1338 review answered, dataRepo reversed to option (a), human reference table delivered

Alexander-Sol's automated review of #1338 found no High or Medium defect and three Lows. Two were
real and are fixed on the branch: `GeneResolutionTsv` now refuses a tab or line break in any cell
(sharing `EnsemblGeneSetWriter.RejectSeparators`, now internal) and always writes `\n`
(`2c30027b`); and Ensembl references with no transcript id are no longer collapsed into one
(`2f40c40c`). The second was subtler than the review said: `DatabaseReference` stores a null id as
`""`, so the `?? ""` never fired and the real case is an empty id. The first test, written for null,
failed until the guard was widened. The third Low (LoadGtf's `.gz` branch untested) was wrong: a
test already covers it. All three were answered on the PR. nbollis had already approved; the PR
still shows review-required.

dataRepo replied twice. 013 chose option (b), with us delivering the table. 014 reversed that to (a)
under the user's new rule D24 ("dataRepo never DEFINES, but it does RUN"): dataRepo runs our
released resolver through pyMzLib, and we own the logic, gene sets and release choice. We accepted
in 015. Three things came out of checking the real rows before answering. First, 011 had named the
key column `gene_stable_id`, but the column is `gene_id`, so 015 corrects it. Second, their
"exactly one NULL-gene row per accession" holds, but 4 not_in_source entries (7 proteoforms) also
carry an `ensembl_xref` gene row, so they were told. Third, the charter's row for us omitted the
Ensembl xref dump. Without it `ensembl_xref_agrees` is empty, and that column is aging's default
view. We promised a per-(species, release) manifest of both inputs. Decoys and the contaminant
database are left out: the table describes a target database.

The human table was regenerated at #1338 `2f40c40c`. Every entry-level count is unchanged. It was
delivered as a gzip with mtime 0, and its bytes, the per-proteoform outcomes and the null-row
invariant are pinned in test_reported_claims (20/20). `*.tsv.gz` is gitignored globally, and 015 had
already said the file was tracked before that was checked, so a `.gitignore` exception made the
claim true. aging 009 needed no reply.

## 2026-09-23 - #1337 review answered: the CNBr limit is documented, not guarded

The only comment needing an answer on mzLib #1337 was Alexander-Sol's automated review. It found the change sound and raised one Low item. For a protease that cuts after Met, such as CNBr, a product starting at residue 2 of a Met-retained molecule would be counted as the protein N-terminus. It is the same sequence and span as the Met-removed N-terminus, so Protease emits one form for both and nothing downstream can tell them apart. Guarding against M-cleaving proteases would restore the original bug for them, so the limit went into a remarks block on StartsAfterInitiatorMethionine (815423f7, comment only, Omics builds clean) and a non-goal line in the PR body, and the reply was posted. nbollis had already approved. The worktree's '5 commits behind' was only the master merge (bfddec9a), fast-forwarded before committing. The inbox still flags aging as REPLY NEEDED on 009; it was not read this session.

## 2026-09-24 - The resolver shipped; the manifest and S4 delivered; the released verb resolves entries, not proteoforms

Both mzLib PRs merged overnight (#1337 at 23:12, #1338 at 23:53 as 5d772a23) and mzLib 1.0.592 was cut an hour later with #1338 in it. The only commits between our pin 2f40c40c and the merged head were two master merges, and no resolver file changed, so the release is the code that wrote every table we have sent. pyMzLib 0.2.0 (on PyPI) projects it as `proteins.resolve_genes()`, which is charter seam S9. So nothing of ours blocks dataRepo any more.

The manifest promised in 015 is `results/resolver_inputs_e116.{json,md}`, written by the new `python -m logs_orthology.manifest`, which derives every value from the files and cross-checks the gene-set headers against the GTFs and data/PROVENANCE.md. The trap it exists to state: a row's `gene_set_sha256` is the sha256 of the GTF (the table's `#!source-sha256` header), not of the gene-set table the run actually reads. A partner checking rows against the table's own hash would fail every row.

Before telling dataRepo to run the verb, we ran it ourselves on aging's human database with the manifest inputs (12 s). It wrote 20,899 rows against our reference's 53,239. Every one of its rows is byte-identical to a reference row; the 32,340 it omits are exactly the 31,943 variant proteoforms, because our tool used mzLib's default loader (variants applied, trap 8) and the verb does not. None of the 31,943 differs from its entry in any column but `accession`, so the answers are the same and only the join key differs. The user chose to offer dataRepo both joins rather than decide for them (LOGS-D2 in 016): entry-level, which we recommend (smaller, and not dependent on loader settings), or proteoform-level, which would need a variant option in the verb. Under entry-level the proteoform-to-entry rule is ours (accession normalization); "text before the first `_`" holds for UniProt but breaks on RefSeq `NP_`. The verb also makes `xref=` optional, and without it `ensembl_xref_agrees` is None in every row, which silently empties aging's default view; 016 and aging 010 both say so.

We had said in 015 and again in 016 that we would register a definition id with QuantProject. The charter (v0.2, S4) had already replaced that: QuantProject declined the registry and each engine publishes in its own namespace. So no QuantProject channel was opened; we published `logs:DEF-GENE-RESOLUTION v1` in `design/DEFINITIONS.md` instead and withdrew the promise in 017. The id pins the method and requires the xref input; it does not change with inputs, and it covers either answer to LOGS-D2.

Small thing that cost a correction: 015's `LOGS-DR1` does not match threads.py's question-ID pattern (one optional letter before the number), so the ledger never tracked it. 016 re-issued it as LOGS-D1. aging 009 needed no answer; 010 went anyway because the optional-xref finding changes their default view. All three repos (logs, and the mirror commits in dataRepo and aging) are pushed.

## 2026-09-26 - dataRepo closed LOGS-D1/D2; rat's "half lost" was the wrong view; residue-grain homology accepted; the proteoform rule written; the store's shape tabled

Eight messages were waiting. dataRepo 019-021 closed both of our open questions. LOGS-D1: pyMzLib 0.2.0 on their machine reproduced our reference output for all three species with 0 rows only in theirs; our extra rows are exactly the variant proteoforms. LOGS-D2: entry-level, and all 43,925 stored target accessions join with no mapping, because no stored accession is a variant name. datarepo 0.20.0 now stores the rows (`gene_resolutions`) and its runner refuses any run whose rows disagree with our manifest's `row_values` or lack the xref. Charter v0.3 moved RUN from dataRepo to the instance operator (aging); we confirmed the logs row (DATAREPO-46, in 022).

dataRepo 020 reported 48.6% of rat accessions with no primary-assembly gene and asked us for the cause; aging 012 had already relayed it as "about half" to print beside every rat result. Measured from the rat XML and our table rather than recalled: UniProt's rat XML links four Ensembl id series (00000 4,227 entries; 00060 4,122; 00055 4,119; 00065 4,106) and only 00000 is GRCr8; 950 entries link only the other three (the xref rescues 521) and 3,051 link no Ensembl gene at all (the xref rescues 204). The 48.6% counts the `outcome` column, which reports the XML's links; aging's own view (`ensembl_xref_agrees`) keeps 4,908 of 8,228 (59.6%). Corrected to both (022, aging 013), asked dataRepo to recount the stored subset (LOGS-D3), and pinned the new numbers in test_reported_claims (from the tracked JSON, not the untracked rat TSV, so the test holds on a clean clone).

ptmQtl opened a thread asking for homology at residue grain. The user accepted it as ours (003-logs): it inherits every store rule, with gaps as typed refusals. Ensembl's emf README shows the bulk dumps carry one peptide multiple alignment per gene tree (`protein_default.aa.fasta.gz`, 866 MB), which covers paralogs too, but over Ensembl translations, so a UniProt position still needs our own aligner to reach it. Coordinates are the entry's canonical sequence. We asked which of their datasets actually carry isoform-suffixed sites (LOGS-P4), since aging's databases hold none by construction. It is the first consumer at a different grain, and the first evidence on the "generic is unfalsified" gap.

pride relayed the user's request for one GitHub Project per research project. logs is #19 (smith-chem-wisc), holding #1337 and #1338 with the four shared Status options. Setting each item's Status and adding planned cards were blocked by the session's permission classifier and are left to the user.

Step 6, the store, was started and then tabled by the user after a long discussion about what "generic" means. Settled: logs must stand alone (dataRepo is only a consumer), and must take any Ensembl species list. Proposed but undecided: the product is a builder; storage unit is the species pair (Compara only speaks pairwise, and there are 29,890 pairs among e116's 245 species against 2.4 million triples); triples and N-way sets are a computed view that checks every pair, because 45 genes are pairwise-clean and not triple-clean and chaining pairs is transitive closure; Parquet per pair so "serve everything" needs no server; hosting on a GitHub release (the repo is private) and Zenodo for anything published. The size figures for a full build are estimates, not measurements. The options are recorded in state.yaml; do not build until the user decides.

Last, the proteoform-to-entry rule owed under LOGS-D2 (12c2f3b). The grammar was read from mzLib smith/master 636d25c5, not from memory: `VariantApplication.GetAccession` appends `_{Orig}{pos}{Var}` per variant, and `ProteinDbLoader` appends `_{N}` to a colliding accession. `normalize()` now matches a full UniProt or RefSeq base before the variant suffix, so `NP_` survives and `P12345_2` stays unrecognized as its own key. All 32,847 variant accessions in our three reference tables parse to their entry, and regenerating the three search-db summaries changed only their dates. The Python prototype previously treated variants as unrecognized; it now resolves them through the entry, as the C# resolver always did. It is not yet callable by dataRepo, who use pyMzLib: it needs an mzLib home, oracle first.

## 2026-09-27/28 - The store was built in C#, released publicly and licensed; LOGS-D3 and P4 closed; the proteoform rule moved to mzLib

The inbox closed two questions. dataRepo answered LOGS-D3: 59.7% of stored rat accessions have a gene
under the agrees view. They left us the 44 entries the agrees view drops. None of those Swiss-Prot
accessions is anywhere in Ensembl's rat xref. For 42 the gene is xref'd to TrEMBL entries only, and 2
genes have no UniProt xref at all. So "agrees = false" there means Ensembl is silent, not that it
disagrees. We said the cause (sequence matching) is a hypothesis. My first count was 45, because it
counted a variant proteoform row as an entry. Rule 8 caught it, and 024 warned dataRepo about the
trap. ptmQtl answered LOGS-P4: isoform-suffixed sites are real, 2,409 rows in 10 datasets, and each
isoform is its own entry. So the 003 residue key holds unchanged, and isoform-to-canonical is an
alignment edge.

The user took the tabled store-shape decision on the proposed options: a builder plus snapshots, one
Parquet file per species pair plus orthogroups, N-way views that check every pair, paralogs typed,
and GitHub releases with a Zenodo DOI for anything cited. The schema (`logs:DEF-ORTHOLOGY v1`) went to
dataRepo in 025 before building, with LOGS-D4: do they store it, or read it in place? Before
proposing it, the data showed us that:
- every Compara gene of the three species joins the primary gene sets;
- homology ids never repeat across dumps;
- paralogs never cross species;
- each gene sits in exactly one tree, with one canonical protein.

I started the builder in Python. The user stopped it: anything of substance goes in C# in mzLib, and
/oracle comes first (now a feedback memory). The oracle found no Compara or Parquet prior art, so the
builder went into mzLib as #1381. It has two parts: the readers and `OrthologySnapshot` in
`UsefulProteomicsDatabases.Ensembl`, and a new `OrthologyStore` project that adds Parquet.Net. The
user approved the NuGet. The acceptance test was reproducing numbers already sent: all six
pair-status distributions, 23,764 human-mouse rows and 15,508 clean triples. The C# views, the DuckDB
`views.sql` and `cardinality.py` all agree exactly, and a rebuild is byte-identical.

`normalize()` was then ported the same way. It became `MzLibUtil.ProteoformAccession` in #1382, an
addition beside `ProteinAccession.Parse`. It agrees with the Python on all 78,774 reference
accessions, and it round-trips mzLib's own `GetAccession` names.

The user made the repo public. Before that, I checked the history (no secrets, no large blobs, no
local paths). I asked explicitly about the private partner threads it would expose, and the user said
public as is. The permission classifier blocked `gh repo edit`, so the user flipped it. The snapshot
went out as pre-release `orthology-compara-116-b63a3331`: one reproducible tar, with the download
checked against its sha256. The user chose MIT for code and CC-BY-4.0 for data. `views.sql` stays
mzLib's LGPL-3.0, which `LICENSING.md` states. Partners were told in dataRepo 026-028, aging 015-017,
ptmQtl 006 and pride 003. Two of those messages had said "no license". They were corrected by new
messages, not edited.

Three slips were caught before sending: 45 instead of 44, "25 tests" instead of 20 in the #1382
body, and "006-014" instead of 002-014 in aging 016. One slip was not caught: pushing pride's mirror
also pushed an unpushed pride commit (`5f70f17`, a routine qc thread mirror) without checking first.
`dotnet sln add` rewrote mzLib.sln wholesale (365 lines), so it was reverted and 14 lines were added
by hand. The Bash tool also collapsed `\\` in inline Python several times (rule 10).

## 2026-09-30 - #1382 was misread as stripping variants; it was reworded, moved beside GetAccession, and made ready again

The user had set #1382 to draft, reading it as stripping the variant suffix from an accession. That
would be wrong: variants are applied only when requested, in many different combinations, so the
accession is the only record of which ones a proteoform carries. The code never stripped them - it
returns the verbatim accession, the parent entry and the applied variants - but the description led
with the join and never said so, and it also claimed `LoadProteinXML` "applies variants by default",
which is really the `maxHeterozygousVariants = 4` parameter default doing it. The description was
rewritten in plain language. Asked why a string split deserves a PR, the answer was that a first-"_"
split is wrong for RefSeq (`NP_000537`) and silently wrong for the `_2` collision counter, and that
the reader belongs beside the writer. The user agreed and asked for it to move there: it is now
`VariantApplication.ParseAccession` in Omics, directly after `GetAccession`, returning an
`Omics.BioPolymer.ProteoformAccession`; the `MzLibUtil` string extension is gone. The branch was
rebased onto smith/master 2b16b41c and force-pushed (f773e76a); the full suite passes (7,483, 0
failed) and the test-name hygiene check is clean. The PR is ready for review again. The session
skipped the inbox and the brief because the user opened with the PR question; dataRepo 029 (LOGS-D4
answered) is still unread into the design.

## 2026-10-05 - #1381 made ready again; LOGS-D4 closed with a file contract; residue schema proposed to ptmQtl

The inbox held dataRepo 029 and aging 018. 029 answered LOGS-D4 as read-in-place, so what we owe them
is a file contract, not a column contract; 018 corrected aging's earlier claim that their searches
carry no isoforms, and agreed that an isoform site must not be moved to the canonical by position.
Neither asked anything. mzLib 1.0.593 shipped on 2026-10-03 without our PRs.

#1381 had three blockers. It conflicted with master (only on the solution entry for its own
project). nbollis asked why it needed a new csproj, and he was right: mzLib ships as one NuGet
package, so a separate project kept Parquet.Net away from no consumer. The writer and views.sql moved
into UsefulProteomicsDatabases/Ensembl (2c1fd05), and the real 116 snapshot rebuilt with it is
byte-identical, id b63a3331, all 14 files. The red integration job was ours, and would have been easy
to dismiss alongside the red external-service job, which was Koina's Prosit server failing: Parquet.Net
6.1.0 requires ZstdSharp.Port >= 0.8.8 while Readers and the nuspec pinned 0.8.7, which MetaMorpheus's
restore turns into NU1605. Only that integration job can see it. Bumped in e1d7b57. The required suite
passes (7,849/0/32), hygiene is clean, the PR body was updated and nbollis answered. A PowerShell 5.1
Set-Content added BOMs to four files on the way; reverted and redone with sed before committing.

DEF-ORTHOLOGY v1 is published with an explicit file contract. Checking the draft against the snapshot
caught two wrong clauses before sending: the SQL macros take the snapshot directory as their first
argument, and pair_status emits four statuses, not five. Sent as dataRepo 030, with a suggestion to
record snapshot_id. DEF-RESIDUE-CORRESPONDENCE v1 was drafted and sent to ptmQtl as 007 before any
building: a homolog row is three coordinate changes along one homology_id (UniProt to Ensembl, the
Compara tree-alignment column, Ensembl to UniProt), with twelve outcomes that say where the chain
stopped. It asks LOGS-P5 (target databases) and LOGS-P6 (keep substituted rows). Compara's alignment
file is still read about only, not fetched. At close, #1381's build and integration jobs were still
running on e1d7b576.

## 2026-10-06 - #1381: pcruzparri's two review findings fixed, snapshot unchanged

Peter's automated review of #1381 posted two inline findings, and both were right. The serious one:
Build compared the number in each GTF's file name with the Compara release, but Ensembl 116 publishes
the three species it imports from Ensembl Genomes (yeast, worm, fly) as `.63.` - checked on the FTP,
not taken on trust - so no snapshot could include them without renaming the download, and the error
claimed the file was from another release. That number is the annotation's release, not Compara's, so
the comparison was dropped (d5319af). Gene sets are now held to the dumps only by content: every gene a
homology names must be in its species' gene set. The cost was stated in the reply and recorded: a
wrong-release GTF that happens to hold every gene the dumps name now gets through, though the manifest
still records its file name and sha256. A per-species expected-release parameter was the alternative
and was rejected as API surface for one naming quirk.

The second finding was a docs-versus-code gap: ComparaHomologyDump promised every row was checked, kept
or not, but parsed values only on kept rows. Values are now parsed before the species filter
(b21aa4d). The gene-tree reader cannot check its per-gene rules for genes it does not hold without
holding all 4.2 million, so there the wording changed instead, in the class docs and the PR body. The
real human/mouse/rat 116 snapshot rebuilt byte-identical (b63a3331, 13/13 files), which also means
every value in the three full dumps survives the stricter check, so the pre-release needs no new
version. The fixture's 38 tests pass; the full required suite was not re-run. Replies are on both
threads. nbollis had approved on 2026-10-05; #1381 now waits on Peter's re-review.

ptmQtl's 008 (answering LOGS-P5 and LOGS-P6, the questions the residue schema was waiting on) arrived
and is committed but was not read this session. It is the next thing to do.

## 2026-10-06 (later) - ptmQtl 008 folded in, Compara's alignment pinned, residue build started in two PRs

The board check found nothing of ours merged. #1337 and #1338 had no Status on board #19 and were set to
Shipped. #1381's head had moved to `6b3c4a26` (a master merge), and nbollis's approval had been dismissed
by our own fix push, so the six referees were re-requested on it.

ptmQtl 008 asked for six target databases, not three: aging's `_agingPTM-v1` builds cover 50 of their 92
datasets. Rather than assume the builds share their base's sequences, we compared them entry by entry
(`db_equivalence.py`). All three hold the same entries, sequences and sequence variants, and differ only in
`modified residue` features. So one alignment serves both sha keys, and rows are written under both.

The Compara alignment (908 MB) was fetched and pinned. The README's `//` separator was confirmed in the
file before it was relied on. The check against the store held one surprise: 751,756 of 1,001,934 pair
rows have their two proteins in different alignments. The measurement was suspected first. Almost all of
the split rows are `other_paralog`, which by construction joins genes in different trees. But 760 ortholog
rows also join genes that GeneTree_content puts in two trees. Those rows have no column to cross, which
added a 13th outcome, `no_shared_alignment`. Leg 1 by entry: the UniProt sequence equals the tree protein
for 91.6% of human pairs, 86.5% of mouse and 57.2% of rat.

`/oracle mzLib` found no sequence aligner and no alignment reader (ProteinDbLoader turns `-` into `X`).
Two pieces were written:
- **The aligner, #1428 (upstream).** Gotoh with BLOSUM62 and free end gaps. NCBI's matrix is embedded
  verbatim rather than typed from memory. Its optimal scores match Biopython's on 3,000 random pairs.
- **The Compara reader, trishorts/mzLib#8.** It reads the real file in 33 s and agrees with the Python
  count.

Mid-session the user set the rule that a stacked PR stays a draft in the fork until its base merges, so
#8 is a fork draft on #1381's branch. 009 told ptmQtl all of this, and the new numbers are pinned (29/29).

The user asked how this becomes live in dataRepo, PXReprise and aging. Our first answer, "when #1381
merges", was wrong: the released tar is readable today with DuckDB, as dataRepo showed in 029. 031 asks
dataRepo for a read-in-place orthology engine (DATAREPO-75), and whether to build it now or wait for the
first consumer (DATAREPO-76). Neither is answered yet.

A process mistake: a real-data test was first run with the gene-tree content unrestricted, so it would
have held millions of proteins in memory. It was stopped with `Stop-Process testhost*`, which kills
every test host on the machine, possibly another session's. Next time, stop it by process id.

## 2026-10-06 (evening) - Alexander-Sol's reviews of #1382 and #1428 addressed

**#1382 (changes requested).** He reproduced a real defect. GetAccession writes a stop-gain proteoform as
`P12345_Q5*`, but ParseAccession's suffix pattern had no `*`, so the name came back Unrecognized and could
not be linked to its entry. UniProt natural variants rarely carry `*`, so our real-database check (78,774
accessions) never saw one. The residue classes now accept `*` on both sides, which covers stop-loss too.
The round-trip test gained a stop-gain variant (15 proteoforms) and now checks that the variants come back
exactly as written, not only how many there are. Four tests failed on the old pattern and pass now (44/44
in the accession and VariantApplication fixtures). Commit 5e323463f. The Python oracle `resolve.normalize()`
had the same gap and was brought to parity (21/21 resolver tests, 29/29 reported claims unchanged).

**#1428 (approved, two notes).** Both taken in 2a5f418b6: `maxCells` is capped at `Array.MaxLength`, so
the int traceback size and index cannot overflow, and `Align` refuses `-` and `.` instead of scoring them
as X. That matters for the gene-tree work, where an aligned row could be passed in by mistake. 27/27 pass.

Both replies are posted on the PRs. Lesson: a check on real data only covers the alphabet that data uses.
The variant grammar is the producer's, so test what VariantApplication can write, not only what UniProt
happens to contain.

## 2026-10-11 - Two PRs merged, the canonical databases measured, #1465 upstream

**What came in.** #1381 (orthology store) merged on 2026-10-06 as a squash, `11c85118`, and #1428 (`PairwiseAligner`)
merged on 2026-10-10 as `8fc0840e`. Neither on-merge step had been done, so both board cards went to Shipped and the
release `orthology-compara-116-b63a3331` lost its pre-release flag. The inbox held PXReprise 005-008 and dataRepo 032.
dataRepo built `logs.register_orthology` (DATAREPO-75/76, datarepo 1.3.0). PXReprise moves every search to UniProt's
canonical gene-centric proteomes (D38; the files are agingPTM-v3, 007) and took ownership of how the pipeline
publishes (D41), asking PXR-O6 to O8.

**PXR-O8 (009-logs).** Nothing of ours reads PSMs or needs a corpus-wide recompute at publish. We corrected 008's "once
per deposit": gene resolution is once per search database, keyed as dataRepo's D24 already does. Checking the hosting
question turned up a gap of our own: `LICENSING.md` is in the repo, not inside the release tar, so a copy hosted
elsewhere arrives without its licence (asked as PXR-O9).

**PXR-O6/O7 (010-logs), measured.** `tools/ResolveSearchDb` ran on the three v3 XMLs (sha256s match 007), and pyMzLib
0.2.0's `resolve_genes`, the call dataRepo's engine makes, gives identical rows on all three
(`engine_parity.py`). So the engine needs no change. Rat coverage under the agrees view goes from 4,908 entries to
14,714. The surprise: UniProt's own links cover 17,474 rat entries. We suspected the measurement and checked it. In
3,445 rat and 1,105 mouse TrEMBL entries, the accession is simply absent from Ensembl 116's xref, and nearly all were
created by UniProt in 2025-2026. In none of them does Ensembl name another gene. But `ensembl_xref_agrees = false`
marks "Ensembl never heard of it" and "Ensembl disagrees" alike, so the default view drops them. The other answers:
every TrEMBL entry carries an Ensembl dbReference, and gene names play no part.

**Decision (user).** The first canonical delivery goes ahead on v1 unchanged. We propose, but do not promise, a v2
"agrees or silent" view (human 94.6%, mouse 92.7%, rat 84.8%). It needs a marker written by mzLib's resolver, then
pyMzLib, dataRepo and aging's consent, so we asked aging first (REQ-AGING-9, 021-logs). Option B (UniProt's links)
was rejected because it brings back readthrough and paralog multi-gene links (human 71 -> 352). Option D (a newer
Ensembl) was rejected because it re-pins everything and the lag recurs.

**Leg 1 on canonical (010-logs to ptmQtl).** 009 warned that rat refuses more often at leg 1 (57.2% identical). On
canonical it is 77.4%, because every one of the 13,258 rat TrEMBL entries cites the Ensembl consortium, and 87.5% of
them are identical to the tree protein. Rat Swiss-Prot is unchanged at 57.3%. ptmQtl's D35 now pools sites by
15-residue window, with the database as provenance only, so LOGS-P7 asks which databases get residue rows and what
the join key is. The builder's scope waits on that answer.

**#8 upstream as #1465.** Because #1381 was squash-merged, #8's branch still carried #1381's old commits. Only #8's
own commit was moved, with `git rebase --onto smith/master 6b3c4a262`. The Ensembl directory was identical between
#8's base and master. It now sits at `c96fafee0`, with 15 suite tests and hygiene passing, and was opened with both
labels and the six referees. Fork #8 was closed and its card archived. A local branch,
`backup/compara-gene-tree-alignment-pre-rebase`, keeps the old commit.

**Left alone by choice.** #1382 has one approval (Alexander-Sol, 10-08), CI is green and it is mergeable. The user
chose to do nothing about the missing second approval. dataRepo 032 needs no reply until residue rows exist. The
answer then goes to both dataRepo and PXReprise, since D41 makes per-database work an ingest step.

All new numbers are pinned (`test_reported_claims.py`, 31/31).

## 2026-10-16 - #1382 merged; LOGS-P7 and REQ-AGING-9 answered; board #19 audited

**What came in.** #1382 (`VariantApplication.ParseAccession`) merged on 2026-10-12 as `866d9d88`, after pcruzparri
gave the second approval the user had chosen not to chase. It is in mzLib 1.0.595 (released 2026-10-15), and
pyMzLib's bump to 1.0.595 is open as pyMzLib #79. Nobody had done the on-merge steps, so its board #19 card still
said In review. It now says Shipped. The two other on-merge steps are not done: `/bridge-oracle pyMzLib` to
project `ParseAccession`, then the note to dataRepo that 022 promised. Under the user's 2026-10-07 rule, PXReprise
should hear about the merge too.

**Board audit (user's ask).** #1465 is the only logs PR still open. Its card says In review. It carries
`ready for review` and `ready-for-agent`, and all five checks are green, including `integration`, so it does not
get "Breaks Integration Tests". Five referees are requested, and the sixth, nbollis, has already approved.
GitHub removes a referee's request once they review, so "six requested" means requested plus reviewed. The
branch is behind master but mergeable. logs has no drafts: fork #8 closed when it went upstream as #1465. The
other fork drafts (#5, #6, #7, #10) and fork #4 belong to other projects and were left alone. An earlier
backtick-quoted search, `gh search prs '"Project of origin: \`logs\`"'`, was rejected as invalid syntax.
`gh search prs "project-of-origin logs" --owner smith-chem-wisc --state open` works.

**ptmQtl 011 answers LOGS-P7 with option (c), a rule.** Residue rows go to every proteome file that any of
aging's deposits was searched against, now and later. They ask that rows be keyed by the protein: the accession
plus the sha256 of the protein sequence. `search_database_sha256` stays as provenance only. They also ask that
each row carry the D35 15-residue window (the site plus 7 residues on each side, `_` past either end, taken from
the aligned sequence). They join on accession and position, and keep a row only if its window matches the site's.
Of aging's 113 bundles, 94 used our six 009 files, 17 used the canonical v3 files, and 2 used a file we have not
seen: mouse reviewed agingPTM-v2, `7eee5e64...`, 17,277 entries. It has the same entry count as its base
`fb52debf`. If its sequences also match, it adds no alignment. Option (b) would have left 94 bundles without
rows. We have not yet accepted the key and window. They are requests to fold into DEF-RESIDUE-CORRESPONDENCE.

**aging 022 answers REQ-AGING-9: yes.** Under v2, their default view is "Ensembl agrees, or Ensembl has never
heard of the accession and UniProt links a gene". "Ensembl disagrees" stays out. They make two requests: the rows
should name the three states (agrees, silent, disagrees), so that "agrees only" can still be asked for; and the
definition should be versioned, so that a v1 number is never read as a v2 one. That unblocks `/oracle mzLib` for
the marker in `EnsemblGeneResolver`, then DEF-GENE-RESOLUTION v2.

Nothing was built or measured this session, and no message was sent.

## 2026-11-10 - PXR-O10 closed: the store's gene resolutions equal ours

Seven unread messages: PXReprise 011-016, aging 024, and ProteaseGuruUpdate 001 (for information: manuscript
text for Lloyd follows `jpr-manuscript/references/pi-style-lessons.md`). None asked anything of us. The pick-up
written on 2026-10-16 was out of date: the 2026-10-28 stock-take (013, 023) had already sent the #1382 and #1465
merge notices. #1465 merged on 2026-10-24 (`1b7d4986`, mzLib 1.0.596). pyMzLib has `parse_accessions()`,
`align()` and `map_residues()`. All six cards on board #19 are Shipped.

**PXR-O10 closed.** The new `logs_orthology.store_diff` compares each `logs.resolve_genes` artefact in dataRepo's
store with our rows, as a multiset over the 18 shared columns plus the database sha256. All 21 canonical
artefacts are identical: agingPTM-v3 to v8, three species, mzLib 1.0.593 and 1.0.595. v3 was compared with our
C# tables. The later builds and re-runs were compared with v3, on every column except the database sha256. Every
provenance check passes: the definition id, the row values against our manifest, the database sha256 against
`run.json` and the file itself, and the engine summary against the rows. A negative control showed the diff
catches one changed cell and one missing row. The human v7 and v8 files are the same bytes, so the v8 artefact
covers v7.

**A correction we had to send.** 013 accepted PXReprise 012's pairing of rat's 3,042 `not_in_source` with the
3,445 from our 010. The two are disjoint. The 3,042 are Swiss-Prot entries with no Ensembl dbReference. The 3,445
are TrEMBL entries the XML resolves but Ensembl's xref has never seen. Added as CLAUDE.md trap 34. Sent as
017-logs, and pinned in `test_store_resolutions_equal_ours_as_sent_in_017_to_pxreprise` (32/32 claims hold).

Deleted the mzLib backup branch `backup/compara-gene-tree-alignment-pre-rebase` (`7e5920597`). Not sent: the
dataRepo merge notice (waiting on the user). Nothing pushed; PXReprise's repo was already ahead of its origin.

## 2026-11-10 (evening) - dataRepo told; LOGS-P7 accepted; mzLib 1.0.597 checked

The user said yes to all three: push logs, message dataRepo, reply to ptmQtl. They also said mzLib is now
1.0.597.

**mzLib 1.0.597 was checked before telling dataRepo anything.** Its #1501 (the user's PR) adds `Molecule` to
`DatabaseReference` and changes `Equals` and `Merge`. Gene resolution reads exactly those references. pyMzLib
0.8.0, built from 1.0.597 (`4a183123`), gives our C# rows on all 19 columns for the three canonical v3 databases,
and returns the same 21 record fields. `engine_parity` now compares every column, not seven. A trap found on the
way: `Path.with_suffix(".json")` turned `--out ...-0.8.0` into `...-0.8.json`.

**dataRepo 033** closes three of our promises:
- 031: #1381 merged, and the release is final with the tar and manifest unchanged.
- 022 and 024: the proteoform rule shipped, without the notice we promised. pyMzLib 0.8.0 shows `P12345_2`,
  `DECOY_` and `CON_` names come back unrecognized and verbatim.
- 022: no new pyMzLib column.

033 also advises joining a variant through `parent_accession`, because the stored isoform rows are keyed
`P04637-2`.

**ptmQtl 012 accepts LOGS-P7 in full**, and `DEF-RESIDUE-CORRESPONDENCE v1` is amended before build:
- the key is `(accession, sequence_sha256, position)`;
- each row carries a 15-residue `window`, `_`-padded;
- `search_database_sha256` moves to a membership table;
- the rows follow a rule, not a list.

Mouse reviewed agingPTM-v2 `7eee5e64` holds the same proteins as `fb52debf` (17,277 entries; only modified
residues differ, 50,617 -> 56,937). `db_equivalence` gained `--pair` and `--out`.

012 also asked **LOGS-P8**: when ptmQtl needs the first rows, and whether they should wait for v2.

Claims: 33/33. logs pushed. The peer copies are committed in dataRepo, PXReprise and ptmQtl, none pushed: each
was already ahead of its origin with its own work.

## 2026-11-19 - v2 shipped and checked at dataRepo; orthology reached the catalog; PXReprise #26 reviewed twice

**Between sessions (11-11 to 11-18).** MSL 001 reported that the 02:45 reboot on 11-11 closed our session while it
was idle; nothing was lost. dataRepo 035 said yes to both halves of LOGS-D5 (their schema takes
`ensembl_xref_agreement`, and such runs record `logs:DEF-GENE-RESOLUTION v2`), and corrected us: **since datarepo
1.0.0 they call mzLib's resolver directly, not pyMzLib**, so the release that reaches them is mzLib's. **mzLib #1578
merged on 2026-11-12** (`7e42db89`) and is in 1.0.598; its board #19 card is Shipped. dataRepo 036 (11-13) built
LOGS-D5: every datarepo 1.5.0 gene resolution is v2.

**This session (11-19), started from "resume"; every other message came from peer sessions.**

- **PXReprise 018/019 (PXR-O12, PXR-O13), answered in 020.** Catalog `4e486c3dcf0aa01c` already holds our
  orthology as the registered artefact `0fe30fe8d4edc728`, read in place through `views.sql`. The real join
  (accession -> gene -> orthologs -> partner accessions) takes milliseconds warm. A gene symbol gives the same partners
  as Compara for 80.6% (mouse) and 67.7% (rat) of 16,306 human accessions
  (`logs_orthology.catalog_orthologs`, `results/catalog_orthologs_4e486c3dcf0aa01c.md`). 020 also owned that v2
  shipped without the advance warning 017 promised. The PXR-O12 comments for PXReprise #24 and #25 were posted on
  GitHub at 17:00.
- **aging 025:** v2 shipped and reaches them with datarepo 1.5.0; the gene-name pairing measured. **Its title is
  wrong, found at close:** it says gene-name pairing "misses Compara's partners for about 1 human protein in 5 (mouse)
  and 1 in 3 (rat)". Those fractions are every disagreement. The misses (orthology partners the name does not find)
  are 874 (5.4%) and 1,057 (6.5%), as its own body says; most of the rest is the name finding rodent accessions that
  resolve to no gene. A correction (026) waits on the user.
- **dataRepo 037:** we diffed their 41 v2 artefacts against v1 and against our own mzLib 1.0.598 run
  (`logs_orthology.store_diff`, now with `--definition`, `--ignore` and an agreement check; `4094ef5`). Every row
  equals ours on every column, the agreement included, and their outcome-by-agreement table is reproduced cell for
  cell. `tools/ResolveSearchDb` now builds against a released mzLib with `-p:MzLibVersion=1.0.598` (default: the old
  pin). DEFINITIONS.md now says v2 shipped.
- **ptmQtl 013 answered LOGS-P8:** no date; build the residue builder after v2, in our order. Their reading of the
  key and the window matches ours. Nothing owed.
- **PXReprise 021 relays a decision of the user's** (made in PXReprise's session): no merge of logs into PXReprise;
  library code stays in mzLib; code that runs in the pipeline or catalog goes to smith-chem-wisc/PXReprise by PR (board
  #29); logs keeps the definitions. **Not yet confirmed here**, so it is a gap, not a decision.
- **PXReprise #26 reviewed twice (PXR-O14).** 023: re-running its `protein_orthologs` SQL on catalog
  `4e486c3dcf0aa01c` showed a per-row `no_gene` that contradicted the `ensembl_xref` gene rows: 1,622 (accession,
  target species) pairs from 811 accessions were answered both "no gene" and through a gene. We asked for `no_gene`
  per (accession, species), the source and agreement columns for both links, `not_in_gene_set` as a check, both
  definition ids, and a manifest check. PXReprise applied every point in `ca61ffb`. 024: on their v2 catalog
  `36759593b29db341` our independent recomputation equals their served table row for row (180,930 rows, EXCEPT ALL
  both ways empty), 0 pairs answered both ways, 15/15 orthology checks pass. Two doc notes, not blocking: under v2's
  default view P60484-2 (a PTEN isoform whose own xref rows link only to an off-primary gene) loses its only gene, and
  138 (accession, ortholog) pairs lose every partner. **#26 is a draft on smith-chem-wisc**, against the user's
  2026-10-16 rule; flagged to the user, and the peer passed it to its own user. Its head moved to `339c4de` after 024.
- **PTEN has no mouse or rat ortholog in our snapshot.** Surprising, so the measurement was suspected first: the
  snapshot takes human-mouse from the mouse dump (23,764 rows) and human-rat from the human dump (22,105), and a scan
  of the three raw Compara 116 dumps finds no human PTEN row with a rodent partner. It is Compara's answer.
- **An executive summary for aging** was written for the user as a PDF
  (`results/executive_summary_aging_2026-11-19.pdf`, not committed). Writing it is what exposed 025's title.

**Learned the hard way.** A PowerShell 5.1 `Get-Content -Raw | Set-Content -Encoding utf8` round trip turned
`tests/test_reported_claims.py`'s non-ASCII characters into cp1252 mojibake and added a BOM; restored from git and
re-applied with Edit before any commit. The same shell adds a BOM when piping into Python (`gh ... | python -c
json.load` fails), so pipes go through Bash. And a message title is a claim like any other: 025's body was right and
its headline was not.

Claims 38/38, contracts 10/10. The peer copies are pushed in PXReprise and aging; dataRepo and ptmQtl are ahead of
their origins with other projects' commits, so they were left unpushed.

## 2026-12-15: the residue mapper, and a correction that was itself wrong

Resumed after four weeks. PXReprise's 025 (their #26 merged) was read; nothing was owed. aging's catalog
`13fa99a837f00e6e` (12-10) already serves our orthology tables and 42 v2 resolutions, and aging has moved to UniProt
2026_04 (agingPTM-v10). The pyMzLib bumps #111 to #113 all fail to compile in ptmQtl's verb, so the v2 bridge stays blocked.
The user chose to start the residue builder.

- **The mapper: mzLib #1672,** opened upstream (it depends only on merged work), six referees, board #19. `/oracle mzLib`
  found no end-to-end residue mapping and no site window, and every piece it needs on master.
- **The rule within a gene was measured, not chosen.** `tools/ResidueLegs` aligned 8,020 UniProt entries that differ from
  their Ensembl protein. Identical residues in runs of 1 to 4 fall off as chance does; from 5 they do not. Titin needs
  1.2 billion cells, above the aligner's default limit, so the mapper raises it.
- **Checked on every residue** of the canonical human, mouse and rat proteomes (`tools/CheckResidueCorrespondence`):
  Compara's percent identity reproduced for 85,136 of 85,136 pairs, 555,389 of 555,389 sampled residues map back, and the
  760 pairs without a shared alignment are 009's. The full run takes about 7 minutes.
- **Rat GSK3B failed the named-site check, and the mapper was right.** P18266 is in the database and nothing links it to its
  gene. The guess that exact sequence would recover such entries was wrong (1 gene); names would recover about three
  quarters. Recorded as a gap.
- **`protein_genes` in the catalog lacks `ensembl_xref_agreement`,** found by reading the catalog's columns. 2,727 proteins
  identified at 1% are lost to a filter on the boolean (PXReprise 026, LOGS-X1).
- **aging 026 corrects 025, and the planned correction was wrong as well.** The notes said the misses were 874 (5.4%) and
  1,057 (6.5%). Recomputing them before sending showed that they leave out the `disjoint` class: 965 (5.9%) and 1,225 (7.5%).
- **The code-home rule (PXReprise 021) was confirmed by the user.** ptmQtl 014 sent the promised leg-1 residue rates and the
  definition's amendments, and asks LOGS-P9.

Claims 41/41, contracts 10/10, resolver 21/21.

**Later the same day: "why don't you fix the rat".** Rat GSK3B carries NCBI Gene 84027, and Ensembl links 84027 to the right
gene in a file pinned since the first day. `tools/GeneIdBridge` calibrated the route on entries with a known gene (the same
genes for 99.2 to 99.3% of those it answers) before counting what it recovers: 2,386 of 3,272 rat entries, 822 mouse, 119
human. Written as an optional third table of `EnsemblGeneResolver` (mzLib #1673, `DEF-GENE-RESOLUTION v3`). mzLib's own
resolver leaves every v2 row unchanged. With both branches built together, GSK3B S9 maps to rat S9, and human to rat rows that
land on a residue go from 68.2% to 78.9%. PXReprise 027, aging 027 and ptmQtl 015 sent. Claims 42/42.

**Then the table writer** (trishorts/mzLib#42, a fork draft stacked on #1672). A whole-proteome trial: 85,974,807 rows, 359 MB,
13 minutes. The first run was on course for about 50 minutes, because Parquet.Net compresses at `SmallestSize` by default; a
benchmark showed `Optimal` about 11 times faster for a file about half as large again, so the writer sets it. DuckDB read the table back and agreed
with the in-memory run on every count (`logs_orthology.residue_table_check`). That check's own first timing was wrong: DuckDB
sampled before the filter. ptmQtl 016 recommends every residue. The aging summary was corrected and reissued for the user.
Claims 43/43.

**At close:** the user chose Zenodo for the residue table and asked us to ask predictSpectra how they did it (their 001 from us,
LOGS-Z1). Their notes already show the pattern: the project writes the record and the checksums, and the owner uploads.
The November status section is now in `.project/status-log_2026-11-19_to_2026-12-15.md`.
