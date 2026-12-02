#!/usr/bin/env python3
"""Validate PMR Skill catalog entries and routing examples without loading Skills."""

import argparse
import re
from pathlib import Path


def validate(root):
    root = Path(root).resolve()
    catalog = root / "Skills/skill-bus/references/catalog.md"
    errors = []
    entries = {}
    examples = []
    for number, line in enumerate(catalog.read_text(encoding="utf-8-sig").splitlines(), 1):
        if not line.startswith("|"):
            continue
        cells = [cell.strip() for cell in line.strip("|").split("|")]
        if len(cells) == 4 and re.fullmatch(r"`[a-z0-9-]+`", cells[0]):
            name = cells[0].strip("`")
            if name in entries:
                errors.append(f"Line {number}: duplicate Skill {name}")
            entries[name] = cells[3].strip("`")
        elif len(cells) == 2:
            examples.append((number, cells[1]))

    if not entries:
        errors.append("Catalog contains no Skill entries")
    for name, relative in entries.items():
        path = (root / relative).resolve()
        if not path.is_relative_to(root) or path.name != "SKILL.md":
            errors.append(f"{name}: invalid entry path {relative}")
            continue
        if not path.is_file():
            errors.append(f"{name}: missing entry {relative}")
            continue
        content = path.read_text(encoding="utf-8-sig")
        frontmatter = re.match(r"\A---\r?\n(.*?)\r?\n---(?:\r?\n|$)", content, re.S)
        declared = re.search(r"^name:\s*([a-z0-9-]+)\s*$", frontmatter[1], re.M) if frontmatter else None
        if declared is None or declared[1] != name or path.parent.name != name:
            errors.append(f"{name}: catalog, frontmatter and folder names must agree ({relative})")
    for number, route in examples:
        for name in re.findall(r"`((?:pmr-|skill-)[a-z0-9-]+)`", route):
            if name not in entries:
                errors.append(f"Line {number}: route references uncataloged Skill {name}")
    return len(entries), errors


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[3],
                        help="Framework root (defaults to the root containing this script)")
    args = parser.parse_args()
    try:
        count, problems = validate(args.root)
    except OSError as error:
        parser.exit(1, f"FAIL: {error}\n")
    if problems:
        parser.exit(1, "\n".join(f"FAIL: {problem}" for problem in problems) + "\n")
    print(f"PASS: {count} Skill entries and routing examples.")
