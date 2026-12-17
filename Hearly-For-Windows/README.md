# Hearly workspace

The Windows implementation lives here. Founder work is linked from the surrounding New Hearly workspace.

| Folder | Purpose |
|---|---|
| [Actual_build](Actual_build/) | Working code, project-specific technical docs, and compiled app outputs |
| [Docs](Docs/) | Architecture, engineering plans, reference documentation, and QA reports |
| [Founder workspace](../README.md) | Product decisions, beta feedback, marketing, and funding |
| [Local](Local/) | Local tests, models, benchmarks, recordings, and archived builds |

## Build entry points

- [Windows solution](Actual_build/windows/Hearly.sln)
- [Animation build](Actual_build/Animation_engine_build/README.md) and [implementation plan](Actual_build/Animation_engine_build/PLAN.md)
- [Shared notepad](Actual_build/Hearly-Shared/notepad-ui/README.md)
- [Retrieval replay](Actual_build/retrival_engine/README.md)

## Founder entry points

- [Product Decisions](../Product%20Decisions/README.md)
- [Beta & Feedback](../Beta%20&%20Feedback/README.md)
- [Brand & Marketing](../Brand%20&%20Marketing/README.md)
- [Finance & Fundraising](../Finance%20&%20Fundraising/README.md)

The Social and Recordings folders use Windows junctions to their original locations because Windows denied moving their directories. Open them through this workspace. Keep the original targets available.

Local data is excluded from the product Git repository. Founder folders sit beside this repository under New Hearly. The local testing folder retains its independent Git history.

See [current development status](Docs/DEVELOPMENT_STATUS.md) for verified functionality and remaining checks.
