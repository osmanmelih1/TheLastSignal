# Controlled night work — pilot only
No unattended run is currently verified. CLI sessions may stop on quotas, permissions, sleep, crashes or editor locks. Do not promise all-night execution. Confirm local tool capabilities and policies before scheduling. Never disable security or grant broad access for convenience.

## Before sleep
Human verifies clean working tree, records base commit, creates isolated task branch/worktree or separate test clone (including valid LFS files), verifies Unity project path and available disk space. Use a separate Unity project instance per working copy; no simultaneous editor access to same project. Approve one small task, allowlist paths and commands, set explicit stop condition (one task, test completion, error or time limit supported by local runner). No paid actions, external uploads, secret access, package changes, destructive Git, direct main push or automatic merges. Ensure laptop ventilation, power and intended sleep behavior. Run short supervised pilot first; permission prompts must stop safely, not be bypassed.

## Candidate queue
NIGHT-01 read-only review of existing C# and test gaps; deliver findings. NIGHT-02 add scoped pure logic tests after code exists; allowed test folder only. NIGHT-03 review actual logs from a human-approved build; report blockers. NIGHT-04 diagnose a reproducible gameplay failure and report suggested pseudocode; only approved non-gameplay tooling fixes may be made on a separate branch. NIGHT-05 analyze profiler captures, no unmeasured performance claims. Do not run these on nonexistent code.

## Morning checklist
Read agent report and logs; inspect status/diff/untracked paths; check no unexpected network/package/scene changes; open correct Unity project; compile and playtest; review with independent agent; human decides commit/PR or discard. Preserve base commit and logs outside tracked directories; never use destructive reset to discard another person's changes.

## Report template
Task/base/branch; start/finish; files changed; commands/tests and observed output; pass/fail/not run; quotas/permission stops; known issues; rollback instructions; recommended next step. Do not mark task complete solely from agent self-report.

The AI development policy does not expand the current pilot. Overnight tasks remain limited to analysis, logs, test support, documentation and approved non-gameplay tooling. No unattended gameplay or NPC edits are authorized by this pilot. Record AI contributions separately from student work under AI_WORKFLOW.md.
