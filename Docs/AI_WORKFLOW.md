# AI workflow — human-led
ChatGPT: design, rubric mapping, planning, prompts and evidence review. Claude Code: architecture tutoring, pseudocode and review of student-written gameplay. Codex: independent review, tests and explicitly assigned non-gameplay tooling fixes. Antigravity: source research, asset analysis, alternative approaches, approved MCP diagnostics. Students decide, test, explain and merge. Roles are defaults, not restrictions on expertise.

## Session protocol
1. Human selects one TASKS ID; checks branch, working tree, base commit and permitted files. Record owner and task scope.
2. Agent reads AGENTS.md and relevant docs, proposes steps and acceptance tests without edits.
3. Human approves exact changes; one writer runs. For graded gameplay/NPC code the writer must be a student, not an agent. Agent edits limited to approved documentation, tests and non-gameplay tooling. Other agents review read-only, not concurrently editing the same project. MCP editor sessions must use the correct local Unity project and known endpoint; no public exposure.
4. Run appropriate EditMode/PlayMode/manual/build checks. Collect actual logs and `git diff --stat`; inspect untracked files too. Agent explains implementation and reports limitations.
5. Independent review by Codex or another student. Human tests and commits. Use small PRs to main, review conflicts especially scenes, .meta, ProjectSettings and Packages. Pull updated main using agreed merge procedure; never force-push.

## Branching
Existing branches main, dev/osman and dev/hayrunisa. Main is stable by team agreement; technical branch protection not confirmed. Use short task branches where needed and isolate overnight changes. Coordinate scene ownership. Before integrating, save and close Unity when appropriate, ensure clean working tree, fetch, inspect changes, resolve conflicts manually with owners, open Unity and test. Do not blindly merge YAML conflicts.

## Prompt template
Task ID: __; base commit: __; branch: __; allowed paths: __; excluded actions: __; read these docs: __; expected behavior: __; acceptance tests: __. Start with plan only. For gameplay/NPC tasks return explanations, pseudocode and review findings; the student implements. For approved documentation/non-gameplay/test tasks implement only scoped changes. Report changed files, tests actually run, output, unresolved issues, and explain how it works. No commit/push/merge unless explicitly requested.

## MCP acceptance
Read Unity version, active scene, hierarchy, console from live tools (not disk inference). Then approved reversible object creation in a disposable scene/branch; verify visible change and delete/revert; inspect Git diff. Record each client separately. TEAM-REPORTED reads covered all three clients on both PCs. Reversible edits were tested with Codex only. Do not assume CLI supports editor functions or that quota equals subscription. If MCP fails, use Unity manually and existing editor test/build workflows; do not block all development on integration.

STUDENT-CONFIRMED by Osman (2026-12-18): the instructor approved joint submission by Osman and Hayrunisa. The official deadline is 27 December 2026. Osman may approve previously agreed team decisions on behalf of the team. This does not grant new permissions or waive explicit approvals. Both students keep meaningful authored commits and can independently explain their contributions. No AI-generated gameplay patches, including automated fixes at night.

Read GEMINI.md explicitly in Antigravity. Automatic discovery and unattended automation remain unverified. Use manual alternatives without delaying independent production tasks. Follow NIGHT_TASKS.md before any pilot. Reuse applicable review evidence and avoid redundant approvals within an unchanged authorized scope.
