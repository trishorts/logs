"""Check a written residue-correspondence table without the code that wrote it.

    python -m logs_orthology.residue_table_check <table dir> <mapper check .json> [--out results/residue_table_check.json]

DuckDB reads the Parquet files and compares them with the outcome counts of tools/CheckResidueCorrespondence, which ran the
mapper in memory. It also recomputes what a reader can recompute: each window, each key, and that a landed row is
exactly one with a target position. Last, it times the two questions a consumer asks.
"""
import argparse
import hashlib
import json
import sys
import time
from pathlib import Path

import duckdb


def main(argv=None) -> int:
    a = argparse.ArgumentParser()
    a.add_argument("table")
    a.add_argument("mapper_check")
    a.add_argument("--out")
    a = a.parse_args(argv)
    root = Path(a.table)
    manifest = json.loads((root / "manifest.json").read_text(encoding="utf-8"))
    con = duckdb.connect()
    rows = f"read_parquet('{(root / 'rows').as_posix()}/*.parquet')"
    one = lambda sql: con.execute(sql).fetchone()[0]  # noqa: E731

    hashes = all(hashlib.sha256((root / f["path"]).read_bytes()).hexdigest() == f["sha256"] for f in manifest["files"])
    counted = {}
    for src, dst, edge, outcome, n in con.execute(
            f"select species, target_species, edge_kind, outcome, count(*) from {rows} group by all").fetchall():
        counted.setdefault(f"{src}->{dst} {edge}", {})[outcome] = n
    expected = json.loads(Path(a.mapper_check).read_text(encoding="utf-8"))
    sizes = con.execute(f"""select path_in_schema, sum(total_compressed_size) from parquet_metadata('{(root / 'rows').as_posix()}/*.parquet')
                            group by 1 order by 2 desc""").fetchall()

    def timed(sql):
        t = time.perf_counter()
        got = con.execute(sql).fetchall()
        return {"rows": len(got), "ms": round(1000 * (time.perf_counter() - t))}

    checks = {
        "every_file_matches_its_manifest_sha256": hashes,
        "outcome_counts_equal_the_mappers": counted == expected["outcomes"],
        "rows": one(f"select count(*) from {rows}"),
        "rows_expected": expected["rows"],
        "landed_exactly_when_there_is_a_target_position": one(
            f"select count(*) from {rows} where (outcome in ('identical', 'substituted')) <> (target_position is not null)") == 0,
        "identical_exactly_when_the_residues_match": one(
            f"select count(*) from {rows} where target_position is not null and (outcome = 'identical') <> (residue = target_residue)") == 0,
        "window_is_15_characters_centred_on_the_residue": one(
            f"select count(*) from {rows} where length(\"window\") <> 15 or \"window\"[8] <> residue") == 0,
        # A window read from its neighbours: shifting the next position's window by one must give this one.
        "windows_agree_with_their_neighbours": one(f"""
            with w as (select distinct accession, sequence_sha256, position, "window" w from {rows} where species = 'homo_sapiens'),
                 n as (select w, position, lead(w) over p nw, lead(position) over p np from w window p as (partition by accession, sequence_sha256 order by position))
            select count(*) from n where np = position + 1 and w[2:15] <> nw[1:14]""") == 0,
        "every_keyed_protein_is_in_the_membership_table": one(f"""
            select count(*) from (select distinct accession, sequence_sha256 from {rows}) r
            anti join read_parquet('{(root / 'proteins').as_posix()}/*.parquet') p using (accession, sequence_sha256)""") == 0,
        "no_duplicate_rows": one(f"""select count(*) from (select 1 from {rows} where species = 'homo_sapiens' and target_species = 'rattus_norvegicus'
            group by accession, sequence_sha256, position, gene_id, homology_id, target_accession, target_sequence_sha256 having count(*) > 1)""") == 0,
    }
    report = {
        "table_id": manifest["table_id"], "residues": manifest["residues"], "files": len(manifest["files"]),
        "bytes": sum(f["bytes"] for f in manifest["files"]),
        "bytes_per_row": round(sum(f["bytes"] for f in manifest["files"]) / checks["rows"], 2),
        "by_file": {f["path"]: {"rows": f["rows"], "bytes": f["bytes"]} for f in manifest["files"]},
        "bytes_by_column": {c: int(n) for c, n in sizes}, "checks": checks,
        "timings": {
            "one_site": timed(f"select * from {rows} where accession = 'P04637' and position = 15"),
            "every_residue_of_one_protein": timed(f"select * from {rows} where accession = 'P04637'"),
            # The sample is taken from a subquery: USING SAMPLE beside a WHERE samples the table before the filter.
            "ten_thousand_human_sites": timed(f"""with s as (select * from (select distinct accession, position from {rows}
                where species = 'homo_sapiens' and residue in ('S', 'T', 'Y')) using sample reservoir(10000 rows) repeatable (1))
                select r.* from {rows} r join s using (accession, position) where r.species = 'homo_sapiens'"""),
        },
        "p53_s15": con.execute(f"""select target_species, target_accession, target_residue || target_position, outcome from {rows}
            where accession = 'P04637' and position = 15 and edge_kind = 'homolog' order by all""").fetchall(),
    }
    ok = checks["rows"] == checks["rows_expected"] and all(v for v in checks.values() if isinstance(v, bool))
    text = json.dumps(report, indent=2) + "\n"
    if a.out:
        Path(a.out).write_text(text, encoding="utf-8", newline="\n")
    print(text)
    print("PASS" if ok else "FAIL")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
