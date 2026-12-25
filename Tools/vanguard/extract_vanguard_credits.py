#!/usr/bin/env python3
"""
Extracts unique author names from Resources/Changelog/ChangelogVanGuard.yml
and prints them as a comma-separated list, suitable for Resources/Credits/VanGuard.txt.

Used by the changelog-update CI workflow to keep the credits file in sync
with the authors who actually landed entries.
"""

import sys
from pathlib import Path

from ruamel.yaml import YAML

CHANGELOG_PATH = Path("Resources/Changelog/ChangelogVanGuard.yml")


def main() -> int:
    if not CHANGELOG_PATH.is_file():
        # No changelog yet — emit an empty file so downstream steps stay happy.
        print("")
        return 0

    data = YAML(typ="safe").load(CHANGELOG_PATH.read_text(encoding="utf-8"))

    if not isinstance(data, dict) or not isinstance(data.get("Entries"), list):
        print("")
        return 0

    authors: set[str] = set()
    for entry in data["Entries"]:
        author_field = entry.get("author") if isinstance(entry, dict) else None
        if not author_field:
            continue
        for name in str(author_field).split(","):
            name = name.strip()
            if name:
                authors.add(name)

    print(", ".join(sorted(authors)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
