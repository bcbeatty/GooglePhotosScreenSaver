"""Pull request check: the changelog was updated and the version was increased.

Enforces the "Pull requests" rules in AGENTS.md. Run by .github/workflows/pr-checks.yml on every pull
request, and runnable locally before creating one:

    python3 tools/ci/check_pull_request.py --base origin/main --title "My change (v0.4.0)"

It compares the working tree with the base branch (a git ref) and exits non-zero with a list of
problems if any rule is broken.
"""
from __future__ import annotations

import argparse
import os
import re
import subprocess
import sys
from pathlib import Path

PROPS = "Directory.Build.props"
CHANGELOG = "doc/CHANGELOG.md"

VERSION_RE = re.compile(r"<Version>\s*(\d+)\.(\d+)\.(\d+)\s*</Version>")
SECTION_RE = re.compile(r"^## \[(?P<name>[^\]]+)\](?P<rest>.*)$", re.MULTILINE)
DATED_RE = re.compile(r"^ - \d{4}-\d{2}-\d{2}\s*$")


def parse_version(props_text: str) -> tuple[int, int, int] | None:
    match = VERSION_RE.search(props_text)
    return tuple(int(part) for part in match.groups()) if match else None  # type: ignore[return-value]


def format_version(version: tuple[int, int, int]) -> str:
    return ".".join(str(part) for part in version)


def sections(changelog: str) -> dict[str, tuple[str, str]]:
    """Maps each "## [name]" heading to (the rest of its heading line, the text under it)."""
    matches = list(SECTION_RE.finditer(changelog))
    result = {}
    for i, match in enumerate(matches):
        end = matches[i + 1].start() if i + 1 < len(matches) else len(changelog)
        body = changelog[match.end():end]
        # The link definitions at the bottom aren't part of the last section.
        body = re.split(r"^\[[^\]]+\]:\s", body, maxsplit=1, flags=re.MULTILINE)[0]
        result[match.group("name")] = (match.group("rest"), body)
    return result


def has_entries(body: str) -> bool:
    return any(line.lstrip().startswith(("- ", "* ")) for line in body.splitlines())


def check(
    base_props: str,
    head_props: str,
    base_changelog: str,
    head_changelog: str,
    title: str = "",
    body: str = "",
) -> list[str]:
    """Returns the problems found; an empty list means the pull request follows the rules."""
    problems: list[str] = []

    base_version = parse_version(base_props)
    head_version = parse_version(head_props)
    if head_version is None:
        return [f"{PROPS} has no <Version>X.Y.Z</Version>."]
    version = format_version(head_version)

    if base_version is not None and head_version <= base_version:
        problems.append(
            f"The version wasn't increased: {PROPS} has {version}, the same as or lower than the base "
            f"branch's {format_version(base_version)}. Bump it (minor for features, patch for fixes)."
        )

    if head_changelog == base_changelog:
        problems.append(f"{CHANGELOG} wasn't updated. Every pull request needs a changelog entry.")

    found = sections(head_changelog)
    if version not in found:
        problems.append(f'{CHANGELOG} has no "## [{version}] - YYYY-MM-DD" section for the new version.')
    else:
        rest, section_body = found[version]
        if not DATED_RE.match(rest):
            problems.append(f'The "## [{version}]" heading needs a date: "## [{version}] - YYYY-MM-DD".')
        if not has_entries(section_body):
            problems.append(f'The "## [{version}]" section has no entries ("- ..." lines).')

    if "Unreleased" not in found:
        problems.append(f'{CHANGELOG} lost its "## [Unreleased]" heading; keep it, empty, above the new version.')
    elif has_entries(found["Unreleased"][1]):
        problems.append(f'Entries are still under "## [Unreleased]"; move them into the "## [{version}]" section.')

    if not re.search(rf"^\[Unreleased\]:\s*\S*compare/v{re.escape(version)}\.\.\.HEAD\s*$", head_changelog, re.MULTILINE):
        problems.append(f"Update the [Unreleased] link at the bottom of {CHANGELOG} to compare v{version}...HEAD.")
    if not re.search(rf"^\[{re.escape(version)}\]:\s*\S+", head_changelog, re.MULTILINE):
        problems.append(f"Add a [{version}] link at the bottom of {CHANGELOG}.")

    if title or body:
        # "0.3.0" or "v0.3.0", ending a sentence is fine; "10.3.0" or "0.3.0.1" isn't the version.
        if not re.search(rf"(?<![\d.])v?{re.escape(version)}(?!\.?\d)", f"{title}\n{body}"):
            problems.append(f'Name the version in the pull request title or description, e.g. "(v{version})".')

    return problems


def git_show(ref: str, path: str) -> str:
    result = subprocess.run(["git", "show", f"{ref}:{path}"], capture_output=True, text=True, encoding="utf-8")
    return result.stdout if result.returncode == 0 else ""


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--base", required=True, help="Git ref of the branch the pull request merges into, e.g. origin/main")
    parser.add_argument("--title", default=os.environ.get("PR_TITLE", ""), help="Pull request title (default: $PR_TITLE)")
    parser.add_argument("--body", default=os.environ.get("PR_BODY", ""), help="Pull request description (default: $PR_BODY)")
    args = parser.parse_args(argv)

    problems = check(
        base_props=git_show(args.base, PROPS),
        head_props=Path(PROPS).read_text(encoding="utf-8"),
        base_changelog=git_show(args.base, CHANGELOG),
        head_changelog=Path(CHANGELOG).read_text(encoding="utf-8"),
        title=args.title,
        body=args.body,
    )

    if problems:
        print("This pull request doesn't follow the rules in AGENTS.md (Pull requests):\n")
        for problem in problems:
            print(f"  - {problem}")
            if os.environ.get("GITHUB_ACTIONS"):
                print(f"::error title=Changelog and version::{problem}")
        return 1

    version = format_version(parse_version(Path(PROPS).read_text(encoding="utf-8")))  # type: ignore[arg-type]
    print(f"OK: version increased to {version} and {CHANGELOG} has a section for it.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
