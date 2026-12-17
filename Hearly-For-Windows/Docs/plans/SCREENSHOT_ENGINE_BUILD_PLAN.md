# Hearly screenshot engine — step-by-step build and live checks

Current implementation and verification are tracked in [development status](../DEVELOPMENT_STATUS.md). This document retains its original design and planning context.


This expands Track 1 Phase 2 and the screenshot portion of Phase 3 in `MVP_BUILD_PLAN.md`. Follow that document's current app permission, retention, model upload and cutover decisions. Implement one step, exercise its real entry point, record observed results, and fix failures before advancing. The capture rules below are proposed thresholds to measure, not verified accuracy claims.

**Current retention decision.** Unique automatic frames are stored locally for up to 24 hours from capture in a 256 MiB archive. The oldest images are evicted first when the archive fills up. Screenshot writes pause on low disk space. OCR text expires at 48 hours. The five-minute checks below describe the previous disk-free release and still apply to the RAM cache and the maximum lifetime of a request-only image.

**Playing Chromium tab and lecture coverage.** Automatic capture first narrows the windows to the verified audio process tree. When that tree owns several Chromium windows, Hearly requires a single playing tab that is selected and visible in its window. Conflicting or unavailable evidence makes the screen context unavailable. A saved transcript opens the first screenshot window. Later changes during ongoing speech can wait up to 45 seconds in bounded RAM and enter history only when a saved transcript confirms that audio interval. Changes immediately following a fresh saved transcript still use the original short screenshot window. An archived baseline prevents an unchanged slide from being saved again when the RAM cache expires. A short first speech chunk reduces the wait for the first saved transcript. Chrome can stop producing updated pixels for a fully covered window, even while its audio continues.

## Behavior to deliver

- Automatic history starts when an enabled app is the active speech source and Hearly can identify its specific window. It takes an initial frame and keeps useful changes while that source is active. Approval for an app covers its automatic audio and confidently identified window screenshots.
- An explicit “Explain this screen/app” request takes a fresh screenshot of the window that was foreground before Hearly took focus. This works for a silent app and for an app disabled for automatic capture. Independent screen exclusions still apply. A generic question does not trigger a fresh screenshot.
- Automatic image bytes, crops, thumbnails, clips and cached previews live in bounded RAM for at most five minutes from each original capture. A question image lives only until its request completes or that five-minute maximum. No screenshot pixel files are created. Transcript text stays local under the 48-hour audio transcript rule; OCR text and metadata need an explicit expiry policy before shipping historical search.
- An LLM receives selected images only when a question needs visual evidence and the configured upload setting permits it. Capture, change detection and OCR run locally.

## Step 0 — Inspect and pin down the current interfaces

Read the current app permission gate, audio source events, `QuestionContext`, Alt+X flow, settings, transcript timestamps and any existing capture/reference code. Write down actual process identity, window handle and time representations. Confirm the foreground window is recorded before the capsule takes focus. Decide where one capture coordinator receives permission, source, pause and question events. Record a clean baseline of startup behavior and storage contents without changing user data.

**Pass:** There is a concrete mapping from the existing entry points to automatic start/stop and request-scoped capture. No assumption that an audio process uniquely identifies a browser tab or window.

## Step 1 — Resolve and validate the window

For automatic capture, map the allowed audio process and its child processes to visible, usable top-level windows. A single verified candidate can be selected. If two Chrome windows could own the sound, report `window_ambiguous` and leave screenshot history unavailable for that source. Validate handle, process identity, visibility, dimensions and exclusion status again immediately before each capture. Detect a closed or reused handle. Do not substitute another browser window or a whole-monitor image.

For an explicit request, save the foreground window identity and process at invocation time, before Hearly takes focus. Revalidate it when the spoken or typed question is classified. Provide a dedicated “Explain this screen” action that captures immediately if the invocation-time pixels matter. Show `window_unavailable` for an invalid target. Test an independently excluded app, a protected/blank capture and Hearly's own window.

**Pass:** One known window yields its identity. Two plausible browser windows yield no automatic frame. A silent editor still supplies the explicit question target. Window closure and foreground changes cannot silently redirect a request.

## Step 2 — Implement one window capture primitive

Use Windows Graphics Capture for a given validated window. Keep pixels in RAM. Capture one initial frame and expose a one-shot method for an explicit question. Attach source ID, window identity, dimensions and timestamp on the same clock used for audio transcripts. Handle resize, scaling, minimization, capture device loss and cancellation. Make frame ownership and disposal explicit so discarded candidate buffers do not linger. Exclude Hearly's overlay from the captured window when applicable.

**Pass:** The developer view shows a legible frame and correct window ID and time on the test editor, a browser video and a slide. Repeated resize/minimize/recovery produces neither a wrong-window frame nor a stuck capture session.

## Step 3 — Connect lifecycle and permissions

Start automatic window capture only after the audio source is active and its app permission passes. Stop on speech/source end according to the audio session lifecycle, app exit, pause, revocation, lock or shutdown. Reject callbacks from an older capture session after a source switch. Keep the one-time question path independent of the app's automatic audio state. When an automatic session cannot map a browser window, keep the audio pipeline running and surface the missing visual context.

**Pass:** Revoke permission while a fixture plays. No later automatic frames appear. Pause/resume, source switch and restart use the current permission; the silent-app explicit question still captures exactly once.

## Step 4 — Capture candidates without saving every check

Take a candidate on source start and check periodically while speech is active. Start by measuring approximately one candidate per second. Add triggers for app/window change, scrolling and a short pause after typing so stable editor states can be checked promptly. Debounce bursts and rate-limit candidates. These triggers should identify activity, never record the keys typed or claim to know browser content from an audio PID alone. Periodic checks remain necessary for unattended lecture slides.

**Pass:** A hands-free slide change and a typing-pause code edit both produce candidates. An unchanged slide over a minute does not fill the retained-frame ring. Log candidate count, reason, cost and time for this development check without logging pixels.

## Step 5 — Compare for broad and tiny changes

Keep the first valid frame. Compare later candidates with the latest retained frame, initially using downscaled luminance and regions or tiles to identify broad changes. Ignore cursor-only motion, capture noise and short transitions where possible. Compare candidate regions at original resolution for small persistent code edits; optionally use accessible window text to corroborate a text change when the app exposes it. Require a short stable interval for tiny changes and keep both before and after frames. Treat motion-heavy video or webcams as moving regions so they do not continuously displace slides. Make thresholds configurable for development and tune them from measured examples.

**Pass:** One slide per state, a distinct frame after adding a semicolon, and no stream of redundant frames from a webcam next to the slide. Record misses and false captures on different themes, font sizes and Windows scaling. No fixed percentage of changed whole-screen pixels may be the sole condition for tiny edits.

## Step 6 — OCR and searchable metadata

After a frame is retained, queue local OCR off the capture path. Use Windows accessibility text when available to complement OCR, with provenance recorded so incorrect OCR is inspectable. Preserve original text, boxes, confidence if available, frame ID, source, window and capture time. OCR failure leaves the image available. Do not use OCR completion to change the original capture time. For exact code punctuation, retain the image as authoritative and compare actual results on the semicolon fixture. Agree and enforce a local OCR text expiry policy before Phase 3 retrieval is released; text can remain searchable only for that declared period after its image expires.

**Pass:** Visible slide terms and a code identifier can be searched by frame ID; OCR lag does not stall candidate capture. Wrong or missing punctuation is marked uncertain, and the original frame remains available only until its five-minute pixel expiry.

## Step 7 — Bound RAM and expire every pixel copy

Put retained automatic frames in a byte-bounded ring with per-frame expiry at capture time plus five minutes. Evict oldest frames early under memory pressure. On timer, read, resume, question handoff and shutdown, remove expired images and copies in previews, clips, OCR work queues and model request staging. An OCR worker cannot revive an expired image. Keep question-specific images out of the history ring and free them at request completion, cancellation or failure. Ensure screenshots are never written to temp folders, logs, databases or crash diagnostics. Keep metadata marked `image_expired` if its searchable text policy permits it.

**Pass:** A real frame is accessible just before five minutes and inaccessible at or after five minutes through every preview, clip and question path, including after sleep/resume. Success, cancellation and provider failure release the one-time frame. Disk inspection finds no new screenshot images.

## Step 8 — Retrieve the moment for a historical question

Search the eligible app's recent transcript and indexed OCR/accessibility text. Preserve source and times, rank matching passages, then select up to three unexpired frames from the matching time range, including before and after when a change is the question. A duplicate frame may have a `last_seen` interval, but its original bytes still expire five minutes from initial capture. Record which phrase, OCR line and time selected each frame. If historical pixels have expired, use available transcript and text with an explicit visual gap; do not describe unseen screen details as observed facts.

**Pass:** A spoken cue finds its correct slide, a code question finds the before/after images within the pixel window, a paraphrase finds the intended moment, and the same question after expiry identifies the missing images honestly. Inspect the evidence bundle before calling any model.

## Step 9 — Answer an explicit current-screen question

Classify the request's screen intent and use its invocation target. Capture one fresh frame for that question, regardless of whether that app is speaking or automatically enabled. Send the image, user's question and any independently relevant transcript excerpt to the configured vision model under the upload setting. Pass grounded visual facts and source IDs to the teaching model. Ensure a screen-only question works with no transcript. Return a clear unavailable explanation when the window or image cannot be captured; handle provider timeout and cancellation.

**Pass:** While enabled Chrome plays audio, focus a silent editor with a distinctive marker and ask “Explain this screen.” The model request contains exactly the editor image and the answer identifies the marker. Chrome remains the only automatic audio source. A generic question takes no one-time screenshot.

## Step 10 — Live exercise and release cutover

Run the full path through the real tray, Settings, Alt+X and model adapter on a CPU-only or modest laptop, and record image/answer latency, OCR lag, CPU, peak RAM, retained/candidate ratio, missed semicolons, duplicate captures and wrong-window incidents. Test slides, browser video with a moving presenter, code with `;` and `+` edits, browser with two windows, an app with no audio, headphones and volume zero, resize/minimize, sleep/resume, pause and revoked permission. Keep observed results in the project's existing test-results documentation.

Build a Release candidate, check clean installation and upgrade with existing user settings and transcripts, quit the older running instance, launch the candidate and repeat the core end-to-end cases. Replace the old launch target after the candidate passes, preserving credentials, models and local transcript data.

**Exit:** Correct window and source, meaningful before/after frames, accurate timestamps, searchable OCR text, bounded five-minute pixels, one-time silent-app explanation, and no regressions in audio or existing question flow are demonstrated on a live build. Report any unverified machine configuration or vision provider path explicitly.
