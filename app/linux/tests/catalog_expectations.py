"""Stable published identities. Keep this list independent of the code under test."""
CORE_CODE = ["night-express", *(f"field-code-{i:02}" for i in range(2, 11))]
CODE_MISSIONS = CORE_CODE + ["field-code-11"]
CODE_WORKSHOPS = ["selection-tabs", "run-cells", "definitions", "comments", "diagnostics", "quick-open"]
CODE_CARDS = CODE_MISSIONS + CODE_WORKSHOPS
PUBLIC_COUNT = 60 + len(CODE_CARDS)  # Five other modules plus ten introductory shell exercises.
BOTH_PROFILES_COUNT = PUBLIC_COUNT + 10  # Distinct desktop file managers.


def assignment_count(app):
    return len(CODE_MISSIONS) if app == "code" else 10
