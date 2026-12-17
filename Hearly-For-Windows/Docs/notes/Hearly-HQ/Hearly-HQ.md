# Hearly HQ
9 December 2026

One place to choose today's task, find project information and capture ideas without losing momentum.

## Today's focus

| Track | Next action | Success |
|---|---|---|
| Founder | G0.1: design one excellent 20-second explanation | Three spoken beats, visual actions and a follow-up |
| Engineering | G2.1: reproduce audio capture checks | Record native tone, cancellation and exclusion results; inspect G1.1 concurrently only as needed |
| Design (optional) | G9.1: prototype handwritten lesson | A simple code block, array and pointer play in sequence |

Ready means selected for upcoming work. Mark In progress only when actually working. Keep one active task per track, and avoid starting design if it blocks the engineering task.

## Project navigation

- [[Hearly-Build-Guide]] — detailed tasks and acceptance criteria (snapshot of repository docs).
- [[Brainstorming]] — ideas, hypotheses and parking lot.
- [[Teaching-Lab]] — ideal lessons, prompts and follow-up examples.
- [[Design-Studio]] — capsule, notepad and animation ideas.
- [[Decision-Log]] — what we decided, why and what evidence would change it.
- [[Experiment-Log]] — technical experiments, checks and results.
- [[Daily-Log]] — what happened and the next concrete action.

The task CSV contains all 64 numbered tasks and their complete descriptions from the build guide. The repository's docs/Hearly-Build-Guide.md is the maintained engineering reference.

## Notion layout

Create a private parent page named Hearly HQ. Under it add the Tasks database plus the notes pages listed above. Import the Tasks CSV into that database. Use the names, IDs and descriptions as supplied. Make Status a status or select property, Group and Track select properties, Priority select, Last updated date, and Evidence or test link a text property (supports local paths and URLs). Keep all other fields text.

Views:
- Today: Status is Ready, In progress or Testing; group by Track.
- Engineering: Track is Engineering; group by Group.
- Founder and AI: Track is Founder; group by Status.
- UI/UX: Track is Design; group by Status.
- Board: group by Status.
- All tasks: table, sort by group and then task ID (use numeric ID sorting where available).
- Validation: Status is Testing or Blocked; show Observed result and Evidence or test link.

Statuses: Backlog, Ready, In progress, Testing, Blocked, Done. Done requires evidence or a documented limitation. Ideas are recorded in Brainstorming until we decide to promote them to tasks. Do not assign dates until an actual commitment is made.

The CSV is an importable starting state. Once Notion is set up, use Notion as the live tracker to avoid maintaining two independent task lists.
