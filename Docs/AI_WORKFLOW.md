# AI workflow — human-led
ChatGPT: design, rubric mapping, planning, prompts and evidence review. Claude Code and Codex can implement approved gameplay and NPC tasks, review code, diagnose issues and write tests. Antigravity: source research, asset analysis, alternative approaches, approved MCP diagnostics. Students decide, test, explain and merge. Roles are defaults, not restrictions on expertise.

## Session protocol
1. Human selects one TASKS ID; checks branch, working tree, base commit and permitted files. Record owner and task scope.
2. Agent reads AGENTS.md and relevant docs, proposes steps and acceptance tests without edits.
3. Obtain explicit human approval for the task and paths. Only one AI agent may write at a time. Other agents review read-only. The writer may create, edit, refactor and debug C# gameplay and NPC code. Scene, component and prefab operations require explicit approval and the verified local Unity MCP project, scene and endpoint. Never expose MCP publicly.
4. AI may write tests within scope. Run only explicitly approved tests and checks, including EditMode, PlayMode and builds. Collect actual logs and `git diff --stat`; inspect untracked files too. Record the task ID, AI tool, contribution, affected files or Unity objects, student contributions, review and actual test results in the task report. Mark unexecuted tests NOT RUN.
5. Independent review by Codex or another student. Human tests and commits. Use small PRs to main, review conflicts especially scenes, .meta, ProjectSettings and Packages. Pull updated main using agreed merge procedure; never force-push.

## Branching
Existing branches main, dev/osman and dev/hayrunisa. Main is stable by team agreement; technical branch protection not confirmed. Use short task branches where needed and isolate overnight changes. Coordinate scene ownership. Before integrating, save and close Unity when appropriate, ensure clean working tree, fetch, inspect changes, resolve conflicts manually with owners, open Unity and test. Do not blindly merge YAML conflicts.

## Prompt template
Task ID: __; base commit: __; branch: __; allowed paths: __; excluded actions: __; read these docs: __; expected behavior: __; acceptance tests: __. Start with plan only. After explicit approval, implement only the agreed changes. Identify AI contributions and distinguish them from student work. Report changed files, tests actually run, output, unresolved issues, and explain how it works. No commit/push/merge unless explicitly requested.

## MCP acceptance
Read Unity version, active scene, hierarchy, console from live tools (not disk inference). Then approved reversible object creation in a disposable scene/branch; verify visible change and delete/revert; inspect Git diff. Record each client separately. TEAM-REPORTED reads covered all three clients on both PCs. Reversible edits were tested with Codex only. Do not assume CLI supports editor functions or that quota equals subscription. If MCP fails, use Unity manually and existing editor test/build workflows; do not block all development on integration.

STUDENT-CONFIRMED by Osman (2026-12-18): the instructor approved joint submission by Osman and Hayrunisa. The official deadline is 27 December 2026. Osman may approve previously agreed team decisions on behalf of the team. This does not grant new permissions or waive explicit approvals. Both students keep meaningful authored commits and can independently explain their contributions. Both students must understand, explain and be able to test the code, including AI contributions. See RUBRIC.md for the separately reported instructor permission and its evidence status.

Read GEMINI.md explicitly in Antigravity. Automatic discovery and unattended automation remain unverified. Use manual alternatives without delaying independent production tasks. Follow NIGHT_TASKS.md before any pilot. Reuse applicable review evidence and avoid redundant approvals within an unchanged authorized scope.

## Automated-first working mode (approved by Osman, CORE 19, 2026-12-19)
The AI writer takes large task packages and verifies them with automated tests first. It reviews its own diff, then runs fix-and-retest loops until checks pass or a real blocker remains. Human manual tests are reserved for major milestones and for what automation cannot verify: device input feel, visuals, audio, HUD readability, performance and the second PC. Commits, pushes, merges, packages, ProjectSettings changes and destructive Git operations still need explicit approval.

Regression tool: `Assets/_Game/Tests/E2E` (Editor and development builds only). Run it from the menu "The Last Signal/E2E". Through MCP, enter Play Mode, call `E2ERunner.Launch("all")` and advance with `EditorApplication.Step`, waiting until Play Mode has fully started before stepping. In a development build, use `TheLastSignal.exe -tlsE2E all -tlsE2EReport <path>`; the exit code is 0 on pass. Reports separate real gameplay from InputBypass (bot input below the device layer), ApiProbe (direct rule checks) and Artificial help. Treat any Artificial entry as a defect to investigate. Report results as AI-REPORTED with the report path. Player builds rewrite ProjectSettings and URP assets (OPEN-B01): check `git status` after every build and restore unapproved changes.
