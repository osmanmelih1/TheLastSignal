
# THE LAST SIGNAL — AGENTS.md

## 1. Project Information

- Project: THE LAST SIGNAL
- Engine: Unity 6.3 LTS (6000.3.30f1)
- Render Pipeline: URP 17.3.0
- Platform: Windows PC
- Language: C#
- Version Control: Git, GitHub and Git LFS
- Developers: Hayrunisa and Osman
- AI Tools: Codex, Claude Code and Antigravity

## 2. Project Priorities

- Complete the Core Edition first.
- Prioritize academic evaluation requirements.
- Maintain a stable, playable and buildable game.
- Add Enhanced Edition features only after core requirements are completed.
- Avoid unnecessary complexity and premature optimization.

## 3. Mandatory AI Rules

- Inspect the existing project before making changes.
- Explain the proposed changes before implementation.
- Obtain explicit user approval before modifying files or Unity scenes.
- Work on one clearly defined task at a time.
- Never modify unrelated files.
- Never delete existing assets without explicit approval.
- Never overwrite another developer's work.
- Never invent test results or claim unverified success.
- Report errors, risks and incomplete tasks honestly.
- Respond to the developers in Turkish unless requested otherwise.

## 4. Unity Rules

- Maintain compatibility with Unity 6000.3.30f1.
- Use URP-compatible assets, materials and shaders.
- Use the Unity Input System.
- Do not introduce legacy input APIs without approval.
- Preserve Unity asset GUIDs and .meta files.
- Do not manually edit Unity-generated YAML unless approved.
- Do not change ProjectSettings without approval.
- Do not install, remove or update packages without approval.
- Do not change the Unity version without team approval.
- Check the Unity Console after implementation.
- Do not save scenes or enter Play Mode without approval.

## 5. Unity MCP Rules

- Verify the active Unity project and scene before executing commands.
- Use read-only inspection whenever possible.
- Obtain approval before creating, modifying or deleting objects.
- Verify the exact object name and Instance ID before deletion.
- Never perform uncontrolled bulk modifications.
- Never expose the MCP server publicly.
- Use the local MCP connection only.
- Keep the approved MCP package revision pinned.
- Verify the result of every scene modification.

## 6. Git and GitHub Rules

- Protect the main branch.
- Work on developer-specific branches.
- Hayrunisa branch: dev/hayrunisa
- Osman branch: dev/osman
- Check git status before and after every task.
- Review git diff before committing.
- Stage only relevant files.
- Use clear and descriptive commit messages.
- Never commit or push without explicit approval.
- Never force push.
- Never merge branches without team approval.
- Never discard another developer's changes.
- Never bypass Git LFS for tracked assets.
- Preserve the existing .gitignore and .gitattributes rules.

## 7. Security Rules

- Never commit API keys, passwords or access tokens.
- Never expose personal credentials.
- Never disable security restrictions without approval.
- Never bypass AI tool permission checks.
- Do not execute unknown scripts or downloaded executables without review.
- Use trusted and appropriately licensed third-party assets.
- Record third-party asset sources and license requirements.

## 8. Team Collaboration

- Coordinate shared scene and prefab modifications.
- Avoid simultaneous editing of the same Unity scene.
- Confirm task ownership before implementation.
- Do not modify another developer's assigned systems without approval.
- Run only one AI agent with write access at a time.
- Review and test changes before switching between AI agents.
- Document important architectural decisions.

## 9. Code Quality

- Write readable and maintainable C# code.
- Use descriptive names for classes, methods and variables.
- Follow existing project conventions.
- Avoid unnecessary dependencies.
- Avoid duplicated functionality.
- Keep gameplay systems modular.
- Handle errors and missing references safely.
- Consider performance on both developers' computers.

## 10. Testing Requirements

After each implementation:

1. Review changed files.
2. Check for compilation errors.
3. Inspect Unity Console.
4. Test the implemented functionality with approval.
5. Report actual test results.
6. Check Git status.
7. Identify remaining issues.

Do not mark a task complete if required verification is missing.

## 11. AI Task Completion Report

Every completed task should report:

- Task summary
- Files created
- Files modified
- Unity objects affected
- Tests performed
- Errors and warnings
- Known limitations
- Git status
- Recommended next step

## 12. Final Rule

Protect project stability, developer work and academic requirements.

If a requested operation is risky, unclear or conflicts with these rules, stop and ask the developer for clarification before proceeding.
