# Hearly retrieval engine

This folder contains the replay runner, regression suite and design record for the Windows retrieval engine. The runner uses the capture readers and runtime selector from the built Hearly app. See [the build guide](DESIGN.md) for the request flow, model assets, verification commands and measured limits. It opens a disposable copy of archived images because the production reader may purge files on open. Semantic inference runs locally. HTTP handoff checks use test doubles.

## 1. Labeled capture

The recorded fixture is the graph-search deck run in `Hearly_Testing/ChromeRoutingQuality/Deck-f759bf3be2d244ca9accee0c7e3c1eaf/Hearly-Capture-Policy-Acceptance`. It includes Windows-captured pixels, Windows OCR, and the saved speech-to-text output. The capture stays in its original directory.

| Label | Value |
| --- | --- |
| Capture session | `de3de031-d210-4c61-a169-beb85c5b1340` |
| Replay time | `2026-12-13T19:28:30+05:30` |
| Question | Why did he mark a vertex as visited when it enters the queue on that slide? |
| Required passage | `9913be80-b42a-4431-bf82-8b3994f315be`, “Marking on insertion prevents neighboring vertices from adding it twice.” |
| Required frame | `57010beb-cbd7-45e2-849f-23606560f851`, `WALNUT Visited set` |
| Slide visible at replay time | `e4841626-8b45-4ce2-95da-aa95303f8382`, `BIRCH Adjacency lists` |

## 2. Run the baseline and scenarios

Run from the workspace root on Windows with .NET 10 and a built Debug copy of Hearly. Set `-p:HearlyBuildDir=<directory>` to use another existing build. The replay uses the existing test assembly name to access Hearly's internal capture types.

```powershell
dotnet restore 'Hearly-For-Windows/Actual_build/retrival_engine/RetrievalReplay.csproj' --configfile 'Hearly-For-Windows/Actual_build/retrival_engine/NuGet.Config'
dotnet run --project 'Hearly-For-Windows/Actual_build/retrival_engine/RetrievalReplay.csproj' --no-restore
```

The runner compares the current slide, a 20-second history window, the existing history finder, and the new selector. It prints the returned IDs and times warm in-memory selection and archived pixel loading separately. The recorded capture tests one historical screenshot and a two-slide transition, including a local vision-to-teacher payload check. The separate authored seven-frame scenario tests candidate before-and-after selection for “Why did he subtract 2?” with OCR empty. Its frame IDs and timestamps are test data. The other cases cover the three evidence paths, cross-session isolation, missing and expired records, ambiguous matches, and the meeting's later conditional update.

## 3. Query a local capture

```powershell
$capture = 'Hearly_Testing/ChromeRoutingQuality/Deck-f759bf3be2d244ca9accee0c7e3c1eaf/Hearly-Capture-Policy-Acceptance'
dotnet run --project 'Hearly-For-Windows/Actual_build/retrival_engine/RetrievalReplay.csproj' --no-restore -- --query $capture 'de3de031-d210-4c61-a169-beb85c5b1340' '2026-12-13T19:28:30+05:30' 'Why did he mark a vertex as visited when it enters the queue on that slide?'
```

The command prints the route, evidence status, transcript excerpts, and candidate frame IDs with timestamps. Append `--pair` when testing a before-and-after question. A pair is a timestamp-based candidate. The selector does not inspect what is drawn in the pixels. The meeting test retrieves the proposal and later speech for downstream interpretation.

Typed questions and completed voice transcripts in the Windows app both enter the retrieval pipeline. Local replay uses test providers for HTTP contract checks. The standalone query command prints the selected evidence.
