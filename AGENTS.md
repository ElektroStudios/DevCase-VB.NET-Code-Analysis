# DevCase VB.NET Code Analysis

## Mandatory DCA Rule Workflow

Always use the `dca-rule-workflow` skill when creating,
reviewing, modifying, refactoring, testing or documenting
DCA analyzers, diagnostic descriptors and code fixes.

### Agent-specific skill resolution

Load the skill from the directory appropriate to the
current agent environment:

- OpenAI Codex:
  `.agents/skills/dca-rule-workflow/SKILL.md`

- Anthropic Claude:
  `.claude/skills/dca-rule-workflow/SKILL.md`

- Other agents:
  Prefer their native skill discovery mechanism.
  Otherwise, use the `.agents/skills/` version.

Load only one version of the skill.
Do not merge or simultaneously load provider-specific
versions of the same skill.

If the preferred version is unavailable, fall back to
the `.agents/skills/` version, if available.

Resolve all reference documents and scripts relative
to the selected skill directory.

Read all relevant reference documents required by the
selected skill and follow its Definition of Done checklist.

If no version of the skill is accessible, explicitly
report this limitation. Do not invent its instructions
or claim compliance with an unread skill.

## General Requirements

- Preserve existing functionality and avoid regressions.
- Repository-specific conventions take precedence over
  general-purpose coding skills.
- Explicit user instructions take precedence over
  skill defaults.
- Never commit or push changes unless explicitly authorized.
- Preserve existing uncommitted changes.
- Always report actual verification results and distinguish
  static analysis, compilation and executed tests.
- Never claim that unexecuted tests have passed.
