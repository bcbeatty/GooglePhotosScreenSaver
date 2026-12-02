"""Tests for check_pull_request.py. Run with: python3 -m unittest discover -s tools/ci"""
import unittest

from check_pull_request import check, sections

BASE_PROPS = "<Project><PropertyGroup><Version>0.2.0</Version></PropertyGroup></Project>"
HEAD_PROPS = "<Project><PropertyGroup><Version>0.3.0</Version></PropertyGroup></Project>"

BASE_LOG = """# Changelog

## [Unreleased]

## [0.2.0] - 2026-12-01

### Added

- Theme integration.

[Unreleased]: https://example.test/compare/v0.2.0...HEAD
[0.2.0]: https://example.test/compare/v0.1.0...v0.2.0
"""

GOOD_LOG = """# Changelog

## [Unreleased]

## [0.3.0] - 2026-12-02

### Added

- Date and place on photos.

### Internal

- New tests.

## [0.2.0] - 2026-12-01

### Added

- Theme integration.

[Unreleased]: https://example.test/compare/v0.3.0...HEAD
[0.3.0]: https://example.test/compare/v0.2.0...v0.3.0
[0.2.0]: https://example.test/compare/v0.1.0...v0.2.0
"""


def run(head_props=HEAD_PROPS, head_log=GOOD_LOG, title="Captions (v0.3.0)", body=""):
    return check(BASE_PROPS, head_props, BASE_LOG, head_log, title, body)


class CheckPullRequestTests(unittest.TestCase):
    def test_a_correct_pull_request_passes(self):
        self.assertEqual([], run())

    def test_version_named_in_the_description_is_enough(self):
        self.assertEqual([], run(title="Captions", body="Version 0.3.0."))

    def test_version_not_increased(self):
        problems = run(head_props=BASE_PROPS, head_log=GOOD_LOG.replace("0.3.0", "0.2.0"))
        self.assertTrue(any("wasn't increased" in p for p in problems), problems)

    def test_version_lowered(self):
        problems = run(head_props=BASE_PROPS.replace("0.2.0", "0.1.9"))
        self.assertTrue(any("wasn't increased" in p for p in problems), problems)

    def test_patch_bump_is_accepted(self):
        log = GOOD_LOG.replace("0.3.0", "0.2.1")
        self.assertEqual([], run(head_props=BASE_PROPS.replace("0.2.0", "0.2.1"), head_log=log, title="Fix (v0.2.1)"))

    def test_changelog_not_updated(self):
        problems = run(head_log=BASE_LOG)
        self.assertTrue(any("wasn't updated" in p for p in problems), problems)
        self.assertTrue(any("no \"## [0.3.0]" in p for p in problems), problems)

    def test_section_without_a_date(self):
        problems = run(head_log=GOOD_LOG.replace("## [0.3.0] - 2026-12-02", "## [0.3.0]"))
        self.assertTrue(any("needs a date" in p for p in problems), problems)

    def test_section_without_entries(self):
        log = GOOD_LOG.replace("### Added\n\n- Date and place on photos.\n\n### Internal\n\n- New tests.\n", "")
        problems = run(head_log=log)
        self.assertTrue(any("has no entries" in p for p in problems), problems)

    def test_entries_left_under_unreleased(self):
        log = GOOD_LOG.replace("## [Unreleased]\n", "## [Unreleased]\n\n- Forgot to move this.\n")
        problems = run(head_log=log)
        self.assertTrue(any("still under" in p for p in problems), problems)

    def test_unreleased_heading_removed(self):
        problems = run(head_log=GOOD_LOG.replace("## [Unreleased]\n\n", ""))
        self.assertTrue(any("lost its" in p for p in problems), problems)

    def test_compare_links_not_updated(self):
        log = GOOD_LOG.replace("compare/v0.3.0...HEAD", "compare/v0.2.0...HEAD").replace(
            "[0.3.0]: https://example.test/compare/v0.2.0...v0.3.0\n", "")
        problems = run(head_log=log)
        self.assertTrue(any("[Unreleased] link" in p for p in problems), problems)
        self.assertTrue(any("Add a [0.3.0] link" in p for p in problems), problems)

    def test_version_missing_from_title_and_description(self):
        problems = run(title="Captions", body="No version here, only 0.3.1, 10.3.0 and 0.3.0.1.")
        self.assertTrue(any("Name the version" in p for p in problems), problems)

    def test_title_check_is_skipped_when_running_locally_without_one(self):
        self.assertEqual([], run(title="", body=""))

    def test_missing_version_element(self):
        self.assertEqual(1, len(run(head_props="<Project />")))

    def test_link_definitions_are_not_counted_as_entries(self):
        # The last section shouldn't swallow the "[x]: url" lines at the bottom.
        self.assertNotIn("example.test", sections(GOOD_LOG)["0.2.0"][1])


if __name__ == "__main__":
    unittest.main()
