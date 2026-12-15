# logs definitions

Charter seam S4 (v0.2): each engine publishes a definition id for every quantity it produces, in its
own namespace, and there is no central registry. A stored result names the definition it was
computed under with `definition_id = logs:<ID> v<N>`.

**Versioning.** The version changes when the method changes, meaning that the same inputs could
give different rows. Changing an input, such as a new Ensembl release, a new gene set or a new
search database, does **not** change the id. Every row carries the sha256s of its inputs, so two
runs under one id are comparable exactly when those columns match.

---

## `logs:DEF-GENE-RESOLUTION v1`: protein accession to stable Ensembl gene

**Status:** published 2026-09-24. **Implementation:** mzLib `EnsemblGeneResolver` (#1338, first
released in mzLib **1.0.592**). pyMzLib 0.2.0 projects it as `proteins.resolve_genes()`, and our
tool is `tools/ResolveSearchDb`. **Row schema:** mzLib `GeneResolutionTsv.Schema`. Read column names
from the schema, not from this page.

### What it answers

For each protein in a search database, the question is which stable Ensembl gene or genes it is a
product of, **counted against one pinned Ensembl gene set**. The answer is a property of the
database, not of a search. It is computed once per (search database, gene set, xref), on stored
files.

### Inputs (per species, per Ensembl release)

1. **The search database**, meaning the decompressed file the search read. Every row carries its
   sha256 as `search_database_sha256`. For real answers the database should be UniProt XML: a FASTA
   carries no gene links, so every protein in it is `not_in_source`.
2. **The gene set**: Ensembl's **primary-assembly** GTF, or the compact table built from it
   (`results/gene_sets/`). Both give identical rows. Rows carry `gene_set_release`, and
   `gene_set_sha256` is **the GTF's sha256**, including when the table was read.
3. **Ensembl's UniProt xref dump** (`<Species>.<Assembly>.<release>.uniprot.tsv.gz`). Rows carry its
   sha256 as `ensembl_xref_sha256`. The verb treats it as optional, **but this definition requires
   it.** Without it, `ensembl_xref_agrees` is empty in every row, and a run is then not a v1 run.

The inputs for Ensembl 116 (human, mouse and rat) are listed with sha256s in
`results/resolver_inputs_e116.{json,md}`.

### Method

- **Gene links come from the search database itself.** For UniProt, these are the entry's
  `<dbReference type="Ensembl">` gene ids, taken from every transcript reference, not only the first.
- **Each linked gene is counted against the gene set.** A gene on the gene set's assembly counts. A
  gene outside it (an ALT haplotype, patch or scaffold) is left out of `n_genes` and counted in
  `off_primary_genes`.
- **Ensembl's xref is a second opinion, not a replacement.** Each gene row records whether Ensembl
  links the same accession to that gene (`ensembl_xref_agrees`). A gene that only Ensembl links gets
  its own row with `source = ensembl_xref`, and it **does not change the accession's `outcome`**.
  `outcome` and `n_genes` always describe the search database's own links.
- **Never a pick.** There is one row per (accession, gene), and an accession with no gene gets exactly
  one outcome row with an empty `gene_id`. No cell joins several genes.
- **Decoys are not resolved.** The database is loaded with no decoys, so a `DECOY_` accession joins
  to no row. A protein loaded as a contaminant is `contaminant_not_mapped` and is never mapped.

### Outcomes (`outcome`, exactly one per accession)

| value | meaning |
|---|---|
| `resolved` | exactly one gene on the gene set's assembly |
| `multi_gene` | more than one gene on that assembly: one row per gene, never a pick |
| `off_primary_only` | linked only to genes outside the gene set (ALT haplotype, patch, scaffold) |
| `not_in_source` | a well-formed accession the database links to no gene |
| `unrecognized_accession` | not a UniProt or RefSeq accession, and linked to nothing |
| `contaminant_not_mapped` | loaded as a contaminant; never mapped, never dropped |

### Views (filters, not modes)

- **The search database's view:** `source = search_database_dbreference`.
- **Ensembl's view:** `ensembl_xref_agrees = true`. This is aging's default gene view (aging 009 §1).
  Name the view whenever you quote a multi-gene count: for human 116 it is 350 entries in the search
  database's view and 69 in Ensembl's.

### Proteoforms

A sequence-variant proteoform that mzLib derives from an entry (`P12345_S70N`) has **its entry's
answer**, in every column except `accession`. This was measured on human Ensembl 116: none of the
31,943 variant proteoforms in aging's human database differs from its entry (pinned in
`tests/test_reported_claims.py`). Whether a table lists proteoforms or only entries is a question of
how it joins, not of the definition. That choice is open with dataRepo as LOGS-D2. Mapping a
proteoform accession to its entry is ours to define (accession normalization, OWNERSHIP). For
UniProt it is the text before the first `_`. That rule does not hold for RefSeq (`NP_000001`).

---

## `logs:DEF-GENE-RESOLUTION v2`: v1's rows, with the xref's agreement named, and a new default view

**Status:** drafted 2026-11-10; **shipped 2026-11-12 in mzLib 1.0.598** (#1578). Agreed in principle by aging (022,
REQ-AGING-9), which asked for two things: name the three states apart, and version the definition.
**Implementation:** mzLib `EnsemblXrefAgreement`. dataRepo's `logs.resolve_genes` writes v2 from datarepo 1.5.0; its
first 41 artefacts equal our own mzLib 1.0.598 run on every column (our 037 to dataRepo). Runs before 1.0.598 are v1.

### What changes from v1

- **One column is added, and nothing else changes.** The new column is `ensembl_xref_agreement`, written last.
  Every v1 column keeps its name, position and values, and that includes `ensembl_xref_agrees`. So a v2 row,
  read without its last column, is a v1 row.
- **The default view changes.** v1's default was `ensembl_xref_agrees = true`. v2's is
  `ensembl_xref_agreement in (agrees, silent)`: Ensembl agrees, or Ensembl has never heard of the accession and the
  search database links a gene. "Disagrees" stays out of the default (aging 022: "a disagreement is still a reason
  to doubt a gene"). v1's view is still `ensembl_xref_agreement = agrees`.

### The agreement (`ensembl_xref_agreement`, at most one value per row)

| value | meaning |
|---|---|
| `agrees` | Ensembl's xref links this accession to this gene. It is exactly the rows where `ensembl_xref_agrees = true` |
| `silent` | the xref has no row for the accession or for its entry. Ensembl has not heard of it, so it neither confirms nor contradicts the link. These are often UniProt accessions newer than the Ensembl release |
| `disagrees` | the xref knows the accession but links it to other genes, not this one. The other genes may be in the gene set, in which case each has its own `source = ensembl_xref` row. Or they may be outside it, in which case no row shows them |
| (empty) | the row has no gene, so there is nothing to agree about. A run without the xref input also leaves it empty everywhere, and such a run is not a v2 run |

- **The keys are the ones `agrees` uses.** An isoform accession with xref rows of its own is judged on those rows
  only. Otherwise its entry's rows are used. A sequence-variant proteoform (`P12345_S70N`) uses its entry's.
- **`agrees` exactly where `ensembl_xref_agrees = true`; `silent` or `disagrees` exactly where it is false;
  empty exactly where it is empty.** mzLib's tests pin this, and so does every real run below.

### Versioning

The table carries no format version, and adding a header line would break every reader that takes the first line
as column names. So the version lives with the run: dataRepo's `run.json` records `definition_id`. Any number
quoted from the default view must say whether it is v1 (agrees) or v2 (agrees or silent).

### Measured on the canonical agingPTM-v3 databases (mzLib, `tools/XrefAgreementCounts`)

Counts are entries. The table is `results/xref_agreement_canonical-v3_e116.json`, pinned in
`tests/test_reported_claims.py`.

| | entries | v1 default (agrees) | v2 default (agrees or silent) | entries with a silent row (TrEMBL) | entries left out only because Ensembl disagrees |
|---|---:|---:|---:|---:|---:|
| human | 20,652 | 19,505 (94.4%) | 19,532 (94.6%) | 27 (11) | 0 |
| mouse | 21,860 | 19,130 (87.5%) | 20,254 (92.7%) | 1,124 (1,105) | 0 |
| rat | 21,471 | 14,714 (68.5%) | 18,203 (84.8%) | 3,489 (3,445) | 0 |

- On these databases, every entry with a disagreeing gene also has a gene that agrees or is silent. So v2's gain
  comes entirely from silent accessions.
- **An isoform can lose its only gene to the default view.** On aging's isoform databases, P60484-2's own xref rows
  link it only to ENSG00000284792, which is not in the GRCh38 primary gene set. Its only gene,
  ENSG00000171862, therefore `disagrees`, while its entry P60484 `agrees`. A consumer filtering on the default view
  must keep such an accession as a refusal, not drop it (aging's 1.5.0 catalog; our 024 to PXReprise).
- These counts reproduce the ones our 010 sent, which a Python re-reading of the xref had computed.

---

## `logs:DEF-GENE-RESOLUTION v3`: v2's rows, plus a gene through NCBI Gene where neither direct source has one (PROPOSED, WRITTEN, NOT RELEASED)

**Status:** asked for by the user on 2026-12-15 ("fix the rat"). In review as mzLib #1673 (2026-12-15).
PXReprise (027), aging (027) and ptmQtl (015) know. Nothing runs it yet.

### Why
In the UniProt 2026_04 rat proteome, 3,272 of 21,416 entries had no gene: UniProt's XML links none in the gene set, and
Ensembl's UniProt xref has none either. Rat GSK3B (`P18266`) is one. Most of them carry an NCBI Gene id, and Ensembl
publishes its own link from NCBI Gene ids to its genes (`<Species>.<Assembly>.<release>.entrez.tsv.gz`, pinned since
2026-09-22).

### What changes from v2
- **A third input,** Ensembl's `.entrez.tsv.gz` for the species and release. A v3 run requires it.
- **New rows, only for an entry with no gene row under v2:** one for every gene of the set that its NCBI Gene ids reach.
  `source = ncbi_gene`. `outcome` and `n_genes` still describe the search database's own links, as for `ensembl_xref` rows.
- **Two columns appended:** `ncbi_gene_id` (the id a row was reached through) and `ncbi_gene_xref_sha256`.
- **Every v2 row keeps every v2 value.** A direct link is never second-guessed.
- **The default view's filter is unchanged** (`agrees` or `silent`). New rows are `silent` unless Ensembl links the
  accession elsewhere.
- **Gene names are not used,** and neither is RefSeq: its ids would add 3 entries in mouse, 1 in human and none in rat.

### Measured (`tools/GeneIdBridge`, `results/gene_id_bridge_e116.json`; agingPTM-v10 databases, entries)

| | entries | with a gene, v2 view | with a gene, v3 view |
|---|---:|---:|---:|
| human | 20,652 | 19,535 (94.6%) | 19,617 (95.0%) |
| mouse | 21,872 | 20,267 (92.7%) | 21,089 (96.4%) |
| rat | 21,416 | 18,144 (84.7%) | 20,530 (95.9%) |

**How far to trust it.** On entries whose gene UniProt and Ensembl agree on, the route gives exactly the same genes for
99.2% (rat), 99.3% (mouse) and 99.2% (human) of those it answers, and a different gene for 22, 1 and 0 entries.

**Known limits:**
- 37 human rows are `disagrees`, so the default view leaves them out. They are entries such as HLA-DQB1 and MICA, which
  Ensembl's xref links only to ALT-haplotype copies, while NCBI Gene leads to the primary one.
- 18 of rat's 2,383 new pairs whose gene has a tree protein are under 50% identical to it (0.8%, against 0.1% for direct
  links). The gene link is kept. The residue mapper refuses their residues by sequence.

**Effect on residue rows** (`results/residue_correspondence_check_ncbi-genes_e116.json`, a local build of both branches):
human to rat rows that land on a residue go from 68.2% to 78.9%, and mouse to rat from 62.9% to 73.2%.

## `logs:DEF-ORTHOLOGY v1`: the orthology store

**Status:** proposed 2026-09-27 and sent to dataRepo (025) before it was built; built the same day.
**Published 2026-10-05**, after dataRepo answered LOGS-D4 (029): they read the Parquet in place, so
what we guarantee is the **file contract** below, not a column contract for their catalog.
**Implementation:** mzLib PR #1381 (branch `feat/compara-orthology-store`, `code/mzLib-orthology-store`).
`UsefulProteomicsDatabases.Ensembl` reads the dumps (`ComparaHomologyDump`, `ComparaGeneTreeContent`),
builds `OrthologySnapshot`, and writes it with `OrthologySnapshotWriter` (Parquet.Net). The writer sat
in its own `OrthologyStore` project until 2026-10-05, when review folded it into
`UsefulProteomicsDatabases`; the snapshot it writes is byte-identical. The on-disk format is
`ensembl-orthology-snapshot` format 1, which is this definition. Our driver is
`tools/BuildOrthologySnapshot`.
**Checked (2026-09-27, human/mouse/rat 116):** the C# views, the DuckDB views and `cardinality.py`
agree on all six pair-status distributions, on 23,764 human-mouse rows and on 15,508 all-one-to-one
human genes. A rebuild is byte-identical.

### What it answers

Given two species, which genes are homologous, as the source asserts them, with every relationship
kept as its own row. Given a set of species, which one-gene-per-species tuples are orthologous in
**every** pair. The store never picks a gene, never collapses one-to-many, and never infers a group
by chaining pairs.

### The product

A **builder** takes any list of Ensembl species and a release, with every input pinned by sha256.
It writes a **snapshot**. Prebuilt snapshots are published as GitHub releases, and any snapshot
cited in a paper gets a Zenodo DOI. A snapshot is never updated in place: a new release, or a new
species list, is a new snapshot.

### Layout of a snapshot

```
<source>-<release>/                     e.g. compara-116/
  manifest.json                         format + version, snapshot_id, release, species, gene_set_sha256, inputs and files with sha256
  genes/<species>.parquet               one row per gene of the species' primary-assembly gene set
  members/<species>.parquet             one row per gene in a gene tree (gene -> group)
  pairs/<species_a>__<species_b>.parquet    species_a <= species_b; species_a == species_b holds that species' paralogs
  views.sql                             the views below, as DuckDB table macros over the Parquet files
```

Species are Ensembl production names (`homo_sapiens`). The unit is the **species pair** because
Compara asserts relationships only pairwise. Triples and larger sets are views, never stored.

### `genes/<species>.parquet`

The rows of the primary-assembly gene set (the gene-set table's columns, verbatim): `gene_id`,
`gene_version`, `gene_biotype`, `gene_name` (nullable), `seq_region`, plus `species`. The manifest
records the GTF's sha256 per species. This is the value a `DEF-GENE-RESOLUTION` row carries as
`gene_set_sha256`, so a consumer can check that a resolution and a snapshot use the same gene set.

### `members/<species>.parquet`

`gene_id`, `species`, `group_id`, `source_group_id`, `canonical_protein_id`.

- `source_group_id` is Compara's gene-tree id (`ENSGT…`), verbatim.
- `group_id` is **ours**: `<source>-<release>:<source_group_id>`. It is unique across sources and
  releases, and it is **never promised stable across releases**.
- In Ensembl 116, each gene is in exactly one tree and has exactly one canonical protein, so this
  is one row per treed gene. The builder refuses a release in which that stops being true, rather
  than choosing.
- A gene with no row here is `not_in_any_tree`.

### `pairs/<species_a>__<species_b>.parquet`

One row per relationship the source asserts. Values are verbatim, and the source's `NULL` stays
null, never 0.

| column | type | meaning |
|---|---|---|
| `homology_id` | string | the source's id for the relationship; unique within the snapshot |
| `relationship_type` | string | Compara's `homology_type`, verbatim (`ortholog_one2one`, `other_paralog`, …) |
| `relationship_class` | string | `ortholog`, `paralog` or `homoeolog`, derived from `relationship_type` |
| `species_a`, `species_b` | string | as in the file name |
| `gene_a`, `protein_a`, `identity_a` | string, string, double | species_a's side; identity is Compara's percentage for that side |
| `gene_b`, `protein_b`, `identity_b` | string, string, double | species_b's side |
| `dn`, `ds` | double, nullable | verbatim |
| `goc_score` | int32, nullable | verbatim |
| `wga_coverage` | double, nullable | verbatim |
| `is_high_confidence` | bool, nullable | null means the source declined to say, not false |
| `source_dump` | string | which genome-specific dump held the row (provenance) |

- **Orientation.** In a cross-species file, the `_a` side is always `species_a`. The builder swaps
  sides where the source listed them the other way round, and each identity moves with its gene.
- **Paralogs are included and typed.** Every paralog type observed in 116 is within one species, so
  paralogs sit in the `<species>__<species>` file. The builder refuses a paralog row that crosses
  species, and refuses a `homology_type` it does not know.
- **Every pair is read from both species' dumps.** Ensembl's README says that each genome-specific
  dump holds an arbitrary subset of that genome's relationships. So the builder reads both dumps,
  keeps the rows for the pair, and deduplicates on `homology_id`. If the same id appears with
  different content, the build fails.

### Views (`views.sql`; filters and joins, not stored)

Every SQL macro takes the snapshot directory as its first argument (`root`), omitted below.

- **`orthologs(a, b)`**: the pair file's ortholog rows, oriented so species `a`'s gene comes first.
- **`pair_status(a, b)`**: one row per gene of `a`, with exactly one status:

  | status | meaning |
  |---|---|
  | `has_ortholog` | at least one ortholog row to a gene of `b` |
  | `no_edge_in_shared_tree` | the gene's tree contains a gene of `b`, but the source called no ortholog |
  | `tree_lacks_target_species` | the gene's tree contains no gene of `b`, so there was nothing to compare |
  | `not_in_any_tree` | in the gene set, but in no gene tree; no call was attempted |

  `not_in_gene_set` is the fifth status. It applies only to a gene id supplied from outside, such
  as a `gene_resolutions` row resolved against a different gene set. The view carries
  `gene_biotype`, so the denominator is **the consumer's choice, and it must be named**: it is not
  the same as `protein_coding` (rule 2).
- **`species_set3(a, b, c)`** in SQL, and **`OrthologySnapshot.SpeciesSet(species…)`** for any
  number of species in mzLib: the one-gene-per-species tuples in which **every pair** has an
  ortholog row. The flag `all_one2one` is set when every one of those rows is `ortholog_one2one`.
  A tuple is never formed by chaining (A~B and B~C does not give A~C), because Compara's pairwise
  calls are not transitive.

### The file contract (what `format_version` 1 promises)

A consumer that reads a snapshot in place (dataRepo, LOGS-D4 (a)) may rely on the following for
every snapshot whose manifest says `format = ensembl-orthology-snapshot` and `format_version = 1`:

- **Layout.** The paths above: `manifest.json`, `genes/<species>.parquet`,
  `members/<species>.parquet`, `pairs/<a>__<b>.parquet` with `a <= b` in ordinal order, and
  `views.sql`. Every species in `manifest.species` has a genes file, a members file, and a pair file
  with every species, itself included.
- **Columns.** The names, order and types in the three tables above, with nulls exactly where the
  tables say a column is nullable.
- **Views.** `views.sql` defines `orthologs(root, a, b)`, `pair_status(root, a, b)` and
  `species_set3(root, a, b, c)` as DuckDB table macros, where `root` is the snapshot directory the
  caller passes. They have the output columns described above. `pair_status` emits the four
  in-gene-set statuses; `not_in_gene_set` is for the consumer to assign to a gene id the snapshot's
  `genes` file does not hold. The helper macro `orthology_pair_file` is not part of the contract.
- **Integrity.** `manifest.json` lists every other file with its sha256, row count and size, and
  every input with its sha256. A snapshot is never changed after it is written.

**What changes the version.** Removing or renaming a file, column or view; changing a column's type
or nullability; or changing what a status means. Each of these makes format 2, and a v1 reader
must refuse a format it does not know rather than guess. **What does not:** a new species list, a
new release, or a new source (each is a new snapshot under the same format), and a view or column
**added** to the end of a table. A consumer must select columns by name, not by position.

**What is not promised.** `group_id` across releases (it is never stable), the bytes of `views.sql`
beyond the macros' names and outputs, and the Parquet encoding details (row groups, compression).
The data is CC-BY-4.0 and `views.sql` is mzLib's LGPL-3.0 (`LICENSING.md`).

### What it does not do

- It does not map protein accessions. That is `DEF-GENE-RESOLUTION`: join its `gene_id` to
  `genes.gene_id`, after checking that its `gene_set_sha256` is the snapshot's GTF sha256.
- It does not merge sources. NCBI, Alliance or HCOP would each be a separate `<source>-<release>`
  snapshot with the same layout, and would never be unioned into one unqualified answer.
- It does not provide residue-level correspondence (ptmQtl). That is built on top of this store and
  is defined separately, as `DEF-RESIDUE-CORRESPONDENCE` below.

---

## `logs:DEF-RESIDUE-CORRESPONDENCE v1`: residue to homologous residue (PROPOSED, BEING BUILT)

**Amended 2026-11-10, before anything was built (ptmQtl 011, LOGS-P7; accepted in 012-logs).** No row has
been written, so the amendment stays v1. Three changes:
- **Databases: a rule, not a list.** Rows cover every proteome file that any deposit in aging's store was
  searched against, now and later. The six-file table below is the 2026-10-05 list, kept as history.
- **The key is the protein, not the file:** `(accession, sequence_sha256, position)` (below).
  `search_database_sha256` moves to a membership table, because one row now serves every file that holds that
  sequence.
- **Each row carries the site's 15-residue `window`**, as in ptmQtl's D35.

Measured for the rule (2026-11-10). The comparison used mzLib 1.0.597's own reader, `tools/CompareSearchDbs`
(`results/search_db_equivalence_mouse-agingPTM-v2_mzlib.json`), not a Python parse (user, 2026-11-10). Mouse
reviewed agingPTM-v2 (`7eee5e64…`) holds the same proteins as its base `fb52debf…`:
- 17,277 entries and 706 variant proteoforms;
- identical sequences, candidate variants, gene names and Ensembl dbReferences;
- only modifications differ: mzLib recognizes 50,777 -> 57,097, on 2,140 entries.

PXReprise reports the same for canonical agingPTM-v4 to v8 against v3 (their 011, 015, 016). Under this key,
they add no rows.

**Amended 2026-12-15, while the mapper was written (no row delivered yet, so it stays v1; sent to ptmQtl in 014).**
mzLib's `ResidueCorrespondenceMapper` follows this text. What changed:
- **Genes come from `DEF-GENE-RESOLUTION v2`'s default view** (agrees or silent), as ptmQtl 013 asked, not v1's agrees
  view. When two databases hold the same protein and link different genes, every gene is used.
- **"Differ" inside one gene now has a rule** (legs 1 and 3, and the `isoform` edge). A residue is carried over only
  when it is the same amino acid in both sequences and sits in an ungapped run of at least **5** such residues. A
  global alignment also pairs two unrelated exons, and some of those pairs match by chance. The run length was measured
  (`tools/ResidueLegs`, `results/residue_legs_e116.json`). `aligner` carries it (`...;identical-run=5`).
- **Four columns added,** because a refusal could not say what the text promised: `species`, `target_species` (which
  species had no homolog), `resolution_outcome` (for `gene_not_resolved`) and `pair_status` (for `no_homolog`).
- **Every source residue gets at least one row for every target species,** whatever the outcome.
- **Residues and relationship types are inputs.** Every residue along every ortholog row would be about 81 million rows
  gene to gene, and `other_paralog` would add 660 million that can only be `no_shared_alignment`. The default is the
  three ortholog types; paralogs are followed when asked for.
- **A target is a database entry,** isoform entries included, never a sequence-variant proteoform.
- **An isoform whose canonical entry no database holds** is `target_gene_not_in_database`. None of the 176 isoform
  entries in aging's agingPTM-v10 files is such a case.

**Status:** proposed 2026-10-05 and sent to ptmQtl (007) before anything was built, as 005 promised.
On 2026-10-06 `/oracle mzLib` ran (`design/ORACLE_residue_correspondence.md`: no aligner and no MSA
reader in mzLib), and the two building blocks were written:
- the pairwise aligner for legs 1 and 3 is mzLib #1428 (`Omics.SequenceAlignment.PairwiseAligner`,
  BLOSUM62, open 11, extend 1, free end gaps). On 3,000 random pairs it gives the same optimal score
  as Biopython (`tools/AlignerOracle`). The `aligner` column carries its `Id`;
- the leg-2 reader is `ComparaGeneTreeAlignment` on branch `feat/compara-gene-tree-alignment`.
  It is stacked on #1381, so it stays a draft in the trishorts fork until #1381 merges.

**Compara's alignment, pinned and checked** (`Compara.116.protein_default.aa.fasta.gz`, 908 MB, MD5
verified; `results/alignment_check_e116.md`):
- it holds 54,308 alignments, one per gene tree, and every row of an alignment has the same width;
- every `protein_a`/`protein_b` in the store, and every member's canonical protein, is in it exactly once;
- **not every store row has a shared alignment.** `other_paralog` rows relate genes in different
  trees, so they never share an alignment. **760 ortholog rows also join genes in two trees** (478
  human~mouse, 278 human~rat, 4 mouse~rat), so there is no column to cross. That case gets its own
  refusal, `no_shared_alignment` (below).

**Leg 1 at entry grain** (canonical entries x genes, agrees view): the UniProt entry's sequence is
identical to its gene's tree protein for human 91.6%, mouse 86.5% and rat 57.2% of pairs. Where they
are identical, leg 1 is the identity and `not_on_ensembl_protein` cannot occur. The residue rate needs
the aligner, and it is reported with the first build.

**Reviewed by ptmQtl (008, 2026-10-05): no changes requested.** 008 answered the two open questions:

- **LOGS-P5, which target databases:** six, not three. aging's three reviewed proteomes plus their
  three `_agingPTM-v1` builds, which have their own sha256 and cover 50 of ptmQtl's 92 datasets.
  Rows are written under each database's own `search_database_sha256`. A build that holds the same
  entries, sequences and sequence variants as its base proteome is aligned **once**, and its rows
  are written under both keys. Measured 2026-10-06 (`python -m logs_orthology.db_equivalence`,
  `results/search_db_equivalence.md`): **all three builds qualify.** Each holds the same entries as its
  base (20,416 / 17,277 / 8,228), with identical sequences and sequence variants, and differs only in
  `modified residue` features (human 56,282 -> 59,564, mouse 50,617 -> 51,372, rat 27,265 -> 30,134). aging's isoform databases give the `isoform` edges.
  **Re-checked 2026-11-10 with mzLib 1.0.597's own reader** (`tools/CompareSearchDbs`,
  `results/search_db_equivalence_<sp>-agingPTM-v1_mzlib.json`), because the first check was a Python XML parse.
  All three builds have the same proteins as their bases:
  - the same entries and the same variant proteoforms (human 31,936, mouse 706, rat 198);
  - identical sequences, candidate variants, gene names and Ensembl dbReferences.
- **LOGS-P6, `substituted` rows:** kept, with both residues.

| species | search database | `search_database_sha256` |
|---|---|---|
| human | `uniprotkb_proteome_UP000005640_AND_revi_2026_09_18.xml` | `760984e8…` |
| human | `uniprotkb_proteome_UP000005640_AND_revi_2026_09_18_agingPTM-v1.xml` | `eaefbb7e…` |
| mouse | `uniprotkb_proteome_UP000000589_AND_revi_2026-09-22.xml` | `fb52debf…` |
| mouse | `uniprotkb_proteome_UP000000589_AND_revi_2026-09-22_agingPTM-v1.xml` | `26ea83c2…` |
| rat | `uniprotkb_proteome_UP000002494_AND_revi_2026-09-22.xml` | `abf612c9…` |
| rat | `uniprotkb_proteome_UP000002494_AND_revi_2026-09-22_agingPTM-v1.xml` | `caf342e1…` |

### What it answers

Given a residue of a protein in a search database, which residue of another protein corresponds to
it, through **one** stated relationship and **one** stated alignment, or, if none does, **where the
chain stopped**. The store's rules all apply: source and release on every row, one relationship per
row, no transitive closure, one-to-many kept, and a refusal is typed, never the nearest residue.

### The residue key (003-logs, 005-logs; amended 2026-11-10, ptmQtl 011)

`(accession, sequence_sha256, position)`:
- `position` is 1-based on that entry's own sequence.
- `sequence_sha256` is the lowercase hex SHA-256 of that sequence: the one-letter amino-acid string, with no
  whitespace, as the database holds it. A sequence-variant proteoform (`P12345_S70N`) is keyed on its sequence
  after the variant is applied.
- The same accession and sequence in several files is **one** set of rows.
- An isoform that a database holds as its own entry (`P02751-8`) is keyed on its own sequence. Nothing is moved
  to the canonical to store it (aging 018 agrees: positions differ).

**Provenance, not key:** a membership table `(search_database_sha256, accession, sequence_sha256)` lists every
file each keyed protein was read from. ptmQtl does not join on it (011). It is what lets a consumer that holds
only a file go from that file to the rows.

**The `window`** (ptmQtl D35): the residue at `position` with the 7 residues on each side, read from the sequence
`sequence_sha256` names, with `_` for each position before 1 or after the end. That is always 15 characters.
ptmQtl joins on accession and position, and keeps a row only when its window equals the site's. A mismatch loses
a row; it can never map a site to the wrong residue. The window is null only for `position_out_of_range`.

### Edges (`edge_kind`)

| edge_kind | from -> to | alignment |
|---|---|---|
| `homolog` | a residue of gene G's entry -> a residue of gene H's entry, where the store holds a G~H row | three legs, below |
| `isoform` | an isoform entry (`P02751-8`) -> its canonical entry (`P02751`) | our pairwise alignment of the two UniProt sequences |
| `variant` | a sequence-variant proteoform (`P12345_S70N`) -> its entry | none for a substitution; an indel needs our pairwise alignment. A guard: ptmQtl 004 found 0 variant sites |

**A `homolog` row is three coordinate changes along one relationship, not three relationships:**
1. UniProt entry of G -> G's canonical Ensembl protein (our pairwise alignment);
2. that protein -> H's canonical Ensembl protein, through the column of Compara's gene-tree alignment;
3. H's Ensembl protein -> each UniProt entry of H in the target database (our pairwise alignment).

Legs 1 and 3 change coordinates within one gene. Only leg 2 crosses a homology edge, and that edge is
one `homology_id` from the store. This is why a row is not a transitive closure. Each leg's positions
are carried, so a consumer can see which leg failed.

### Row (one per source residue x target gene x target entry; never a pick)

| column | meaning |
|---|---|
| `species`, `accession`, `sequence_sha256`, `position`, `residue` | the source residue (the key, plus its species and the residue read from the sequence) |
| `window` | the source residue's 15-residue window (above) |
| `edge_kind` | `homolog`, `isoform` or `variant` |
| `target_species` | on every row, so a refusal says which species it is about |
| `target_accession`, `target_sequence_sha256` | the target entry, keyed the same way; its files are in the membership table |
| `target_position`, `target_residue` | null exactly when `outcome` is a refusal |
| `outcome` | exactly one value (below) |
| `resolution_outcome` | `gene_not_resolved` rows: the gene resolution's own outcome |
| `pair_status` | `no_homolog` rows between two species: the store's status of the source gene in the target species |
| `gene_id`, `target_gene_id` | `homolog` rows only: the genes, from `DEF-GENE-RESOLUTION v2` rows under its default view |
| `homology_id`, `relationship_type`, `orthology_snapshot_id` | `homolog` rows only: the store row, verbatim, and the snapshot it came from |
| `ensembl_protein`, `ensembl_position`, `target_ensembl_protein`, `target_ensembl_position` | `homolog` rows only: legs 1 and 2, null after the leg that failed |
| `msa_sha256` | the Compara alignment file's sha256 (`homolog` rows) |
| `aligner` | the id of our pairwise method and its parameters, versioned like a definition |
| `gene_set_sha256`, `target_gene_set_sha256` | as in `DEF-GENE-RESOLUTION`, so the rows can be checked against both gene resolutions and the snapshot |

### Outcomes (`outcome`)

| value | meaning |
|---|---|
| `identical` | aligned, and the target residue is the same amino acid |
| `substituted` | aligned, and the residue differs (S to T, say). Whether that conserves the site is ptmQtl's call, not ours |
| `residue_mismatch` | the residue the caller supplied is not at that position in the source entry. The coordinates are wrong, so nothing is mapped |
| `position_out_of_range` | the position is beyond the source sequence |
| `gene_not_resolved` | the source accession has no gene in v2's default view; the resolution's own `outcome` is carried |
| `no_homolog` | the store holds no row of the requested kind between the genes; the store's `pair_status` is carried |
| `not_on_ensembl_protein` | leg 1: the residue sits where the UniProt entry and G's Ensembl protein differ (not in an identical run of 5 or more) |
| `no_shared_alignment` | leg 2: the store relates G and H, but their proteins are in different Compara alignments (different gene trees), so no column joins them. Always true of `other_paralog`; true of 760 ortholog rows in 116 |
| `gap_in_target` | leg 2: the alignment column is a gap in H's protein |
| `not_on_target_entry` | leg 3: H's Ensembl residue has no counterpart in that UniProt entry (the same rule as leg 1) |
| `target_gene_not_in_database` | no entry in the target species' files resolves to H. The protein may be there unlinked (rat GSK3B, `P18266`: neither UniProt nor Ensembl 116 links it to a gene); on an `isoform` edge, no file holds the canonical entry |
| `isoform_specific` | an `isoform` edge: the residue is in a region the canonical entry does not have (fibronectin EDA/EDB/IIICS, lamin C's C-terminus) |
| `variant_changed_span` | a `variant` edge: the residue is inside the changed span of an indel |

A refusal row keeps every column known up to the failure, so "no ortholog", "ortholog, but a gap" and
"we never got as far as the alignment" stay distinguishable.

### What it does not do

- It does not call conservation, and it does not judge whether a modification is shared. That is
  ptmQtl's (their 001).
- It does not chain: a mouse residue reaches a rat residue through the mouse~rat row, never through
  human.
- It does not pick one target when a gene has several orthologs or a target gene several entries.
