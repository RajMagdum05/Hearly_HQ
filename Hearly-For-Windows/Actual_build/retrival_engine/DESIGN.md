# Hearly retrieval design and build record

## Request to evidence

1. Keep one Windows entry point for completed voice transcription and submitted text. Keep the exact question for the answer model.
2. Classify a question before reading disk. A standalone explanation needs only the question. A request with no subject needs clarification. A specific screen request can use a fresh frame. Historical references require retained, permitted evidence.
3. Use the active capture session when available. Otherwise narrow by foreground app and accept a single eligible session. Unresolved session ambiguity requires clarification. Keep a snapshot of capture time for replay and exclude future or expired records.
4. Read only the stores needed by the route. Rank transcript passages using word matches and normalized terms. Use timestamped OCR for visual topics. Keep image selection separate from reading image bytes. An explicit relative time anchors historical lookup.
5. For short explanations include the matching passage and nearby speech. Decisions may need later turns. Keep proposal and conditional language in chronological order. For before-and-after requests return candidate frames on either side of the explanation.
6. Provide the model with the original question, route, timestamped source references and evidence. Skip model inference for a source-specific request with missing or ambiguous evidence. For a general question send no capture content.
7. Reuse the Windows cancellation, image permission and model adapters. Build the runtime inside the Windows checkout so an independent checkout can compile. Keep replay cases and this guide in the workspace retrieval folder.
8. Compare current context, recent history and ranked retrieval on the recorded graph lecture. Exercise source isolation, order independence, absence and ambiguity on deterministic fixtures. Inspect outbound request JSON using a local HTTP test double.

## Boundaries to measure

The selector's in-memory time, loading an archived frame, reading the stores, and waiting for inference are separate costs. Record each measurement with its scope. Question wording, lecture domain, speech recognition quality, missing slides and unrelated meeting topics can each change retrieval accuracy. A matching timestamp alone cannot verify a visual claim.

## Implementation walkthrough

### 1. Establish the baseline

Replay the graph-search capture at the question timestamp in the README. The active slide is about adjacency lists. The target speech explains why marking a vertex on insertion prevents duplicate work. Compare the current frame, the latest 20 seconds, the original Windows finder and the runtime selector against the same labels. Keep the old finder as the comparison implementation.

### 2. Connect typed and spoken input

In `App.xaml.cs`, typed submission passes the text to `RouteQuestion`. Voice submission strips the wake phrase, checks for cancellation and passes its final transcript to the same method. Each new request cancels a pending answer. The UI records the actual reply against the original question. The model adapter accepts an optional injected provider for local integration testing.

### 3. Decide whether a source is needed

`QuestionRetrieval.cs` and `Retriever.cs` implement local English intent rules. An explicit current-screen request uses Windows capture. A general question such as “Explain compound interest” goes directly to the answer adapter. “Explain me” asks for a subject on a fresh conversation. After an answered question it can refer back to the previous topic. A grounded follow-up reuses the prior source scope and retrieves again. This avoids relying on a previous generated answer as evidence.

### 4. Establish scope and time

Snapshot the allowed apps, question time and active monitor. If no active session is available, consider the foreground app. With several remaining sessions, use a distinctive lexical match only when one session has at least two matching terms and leads the runner-up by at least two. Otherwise request clarification. Filter records by original capture time and expiry. For older records without an app ID, visual metadata from a single identifiable app can establish the mapping.

### 5. Prepare transcript data for fast repeated questions

`LocalTranscriptStore` remains the source of truth. Reuse parsed chunks on subsequent reads, checking file presence, write time and size. Saving, replacing, deleting and purging a record update the parsed cache. Scanning the directory also reconciles removals made by another store. The parsed cache holds up to 8,192 records. The app reads the transcript store on a worker and checks cancellation while enumerating files.

### 6. Prepare local semantic vectors

After the transcription worker successfully saves a captured chunk, offer it to a bounded background queue. The capture worker never waits for the encoder. When the 32-entry queue fills, newer jobs replace older pending jobs. Search can encode any missing vector on demand.

`LocalSemanticSearch.cs` loads the bundled quantized MiniLM ONNX model on first use. It applies lowercasing, accent normalization and WordPiece tokenization, with a 128-token input cap including the special tokens. It runs the encoder on CPU and pools the token outputs into a normalized vector. The dot product of two normalized vectors gives their cosine similarity. Vectors are associated with parsed transcript objects through weak references. There is no persistent vector index to reconcile with deletion.

### 7. Search and resolve uncertainty

Filter scope first, then score the exact question's normalized terms against eligible transcript and OCR text. For a query with at most one matching lexical term in any passage, rank the session's speech using the local encoder as well. A semantic-only hit must reach 0.40 cosine similarity. Lexical overlap and semantic similarity contribute to the combined score. Widely separated competing moments within the configured score margin produce an ambiguity result. These starting thresholds have been exercised on the included fixtures and still need calibration on held-out sessions.

Explicit relative times use a time-centered window. A “just now” request prioritizes recent speech. A session recap samples up to twelve passages in chronological order across the retained session. It represents a long meeting with selected excerpts.

### 8. Recover the lecture or meeting evidence

For an ordinary topic, collect the relevant passage and neighboring speech around the anchor. For a decision, continue forward for up to 30 minutes, stopping at a recognized topic transition. Keep the anchor and prioritize relevant turns and decision language when there are more than twelve passages. The meeting fixture demonstrates why the Friday proposal, the QA delay and the conditional Monday update all matter.

For a named slide transition, match both names to OCR from the same window, then require a unique ordered pair. For an unnamed before-and-after question, find frames bracketing the explanation. A single visual question can return one frame. Retained OCR can still supply text evidence when a matching image has expired. The evidence selector identifies candidate images. The vision adapter is responsible for observations about their contents.

### 9. Assemble and deliver the model request

Use the exact question and an optional follow-up topic. The teacher request distinguishes general and source-based modes. Payloads carry transcript IDs, session IDs, UTC offsets and capture times. OCR carries frame-linked IDs. Source excerpts are limited to 1,800 characters each. The vision request includes selected images under stable IDs. The adapter validates the source IDs in returned observations before forwarding them to the teacher. Missing and ambiguous source requests produce a user-facing explanation or clarification. Image permissions are checked before loading and sending frames.

### 10. Verify each boundary

| Test | What it exercises |
| --- | --- |
| Recorded graph lecture | Earlier passage and slide, plus an ordered pair of actual archived slides |
| Replayed archived pixels | Valid PNG payloads sent to a local vision double, returned source references carried into the teacher request, pixel buffers released |
| Authored seven-frame timeline | Timestamp-based pair selection with OCR absent |
| Decision changes | Proposal and later condition, topic change, and asking before the decision existed |
| Agriculture paraphrase | Local semantic ranking across different vocabulary |
| General questions | Biology, finance, cooking and terminology bypass captured evidence |
| Scope and lifecycle | Blocked app, multiple sessions, missing images, expired evidence, cache replacement, deletion and cancellation |
| Consistency | Twenty-four concurrent permutations of the same evidence return identical source IDs |
| Windows submit path | A typed source question and a general question traverse the WPF dispatcher and reach a local teacher double |

The HTTP tests run offline. They inspect the serialized model request and exercise the adapters with controlled responses. The recorded pixel test rebases the replay frames' time solely for the adapter's real-time expiry check. The voice transcription checks and typed dispatcher checks exercise different portions of the shared submission path.

### 11. Reproduce the checks

From the workspace root, with restored dependencies and .NET 10 installed:

```powershell
dotnet build Hearly-For-Windows/Actual_build/windows/src/Hearly.App/Hearly.App.csproj --no-restore
dotnet run --project Hearly-For-Windows/Actual_build/retrival_engine/RetrievalReplay.csproj --no-restore
dotnet run --project Hearly-For-Windows/Actual_build/retrival_engine/RetrievalReplay.csproj --no-restore -- --semantic-benchmark
dotnet run --project Hearly-For-Windows/Actual_build/windows/tests/Hearly.App.Tests/Hearly.App.Tests.csproj --no-restore -- --retrieval-handoff
dotnet run --project Hearly-For-Windows/Actual_build/windows/tests/Hearly.App.Tests/Hearly.App.Tests.csproj --no-restore
```

The Windows project includes the runtime under `windows/src/Hearly.App/retrival_engine`. Its model assets are copied into `models/retrieval` in the build and publish outputs. The model notice records the download revision, hashes and license. Replay uses the built Windows assemblies.

### 12. Interpret timings and remaining coverage

In one local Debug replay the captured lecture's warm lexical selector took 0.61 ms at p50 and 1.13 ms at p95. Archived pixel loading took 11.43 ms and 15.69 ms respectively. In a separate process, a 512-passage same-session semantic query took 2.09 seconds to load the model and encode previously unseen passages. With cached passage vectors, p50 was 10.59 ms and p95 was 16.82 ms over 50 repetitions. That benchmark uses synthetic passages, including many similar distractors. None of these times includes remote answer generation.

The evaluation covers one recorded graph lecture and authored meeting and lecture scenarios. English routing rules, semantic thresholds, implicit meeting topic changes, similar slides and long-session cold starts can still produce misses. The mock providers validate the handoff. Answer quality with a configured live model, end-to-end microphone latency, multilingual recall and representative accuracy across real meetings still require separate evaluation.

## Final verification

Debug and Release Windows builds completed with zero errors and warnings. The Release output includes the encoder, vocabulary, notice and license. Three consecutive replay runs each passed all 38 assertions. The separate Windows submission test passed both the grounded and general cases. The existing Windows app suite passed 172 checks.
