# Skillscape instructions for GitHub Copilot

Read and follow [AGENTS.md](../AGENTS.md) for shared project guidance and
[the agent workflow](../docs/agent-workflow.md) for commands and unresolved decisions.
Keep shared guidance in those files rather than duplicating it here.

Check the [task list](../specs/001-skillscape-app/tasks.md) and actual tree for
the current scope. Foundation tests cover the domain, SQLite and the Blazor
shell. Directory, profile and search stories need their own verification.

Before implementing a task, read its spec and the constitution, check document
conflicts, preserve inward Core dependencies, and follow test-first development.
Do not silently decide the unresolved authentication policy or claim CI passed when
no CI workflow ran. Review changes for lost data, missing validation, archived member
visibility, duplicate skills, and deviations from acceptance criteria.
