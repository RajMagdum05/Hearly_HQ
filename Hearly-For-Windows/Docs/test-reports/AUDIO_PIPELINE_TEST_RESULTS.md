# Hearly Windows audio pipeline test results

12 December 2026

## Build and inputs

The Windows Release candidate uses Faster-Whisper 1.2.1 and CTranslate2 4.9.2 on CPU INT8, with a maximum of four worker threads. The packaged Python 3.12 runtime uses the dependencies from Local_STT_Testing. Both weight sets came from the existing local Hugging Face cache. The worker runs offline and receives PCM over anonymous pipes. The original Whisper.net runtime and GGML selection path were removed. Playback and microphone questions share the local worker.

The normal data directory is %LOCALAPPDATA%\Hearly\Transcripts. The test session could not write there. Desktop acceptance uses HEARLY_ISOLATED_STT_TEST=1 to select %TEMP%\Hearly-Stt-Acceptance\Transcripts. The command-line tests use temporary per-run directories. Each JSON row has process identity, session, capture time range, text, model ID, detected language, probability, gap/interruption flags and expiry.

## Component runs

- Release build succeeded with zero errors and warnings. The desktop suite passed 89 checks, the Listen suite passed 44 and the VAD suite passed 14.
- The source selection checks cover silent foreground windows, foreground browser children, loudest-first fallback, PID reuse and exclusion of the NVIDIA Broadcast relay. The independent process probe captured a peak of 450 versus 1 for unrelated playback. A separate zero-level virtual speaker probe captured 175,077 frames at a peak of 4,169 with zero gaps. There was no independent headphone endpoint.
- The controlled test clock preserved JSON until one tick before 24 hours, then removed it at exactly 24 hours. Restart cleanup, read cleanup, stale completions and Delete all passed. The desktop schedules cleanup on startup and every 30 seconds. Expired rows are also removed before reads.
- The buffer tests verified clearing on completion, language rejection, queue overflow, cancellation and shutdown. Test storage contained JSON and temporary JSON writes only. File observations cover Hearly’s transcript directories.
- The first Windows loopback run on the personal clips selected Base, Swift, Swift and Base across English, Hindi, Hinglish and English. Eight chunks yielded 12 segments. The aggregate check failed without a specific diagnostic, so the harness now prints dropped packets, unexpected files and source mismatches. A subsequent run timed out. A separate early short-clip run hit an MKL allocation failure.

## Labelled model tests

The tests in windows/tests/Hearly.App.Tests/stt_acceptance.py send mono PCM fixtures through the packaged worker. All seven automatic routes and both manual choices passed the model, script and timestamp checks. Automatic results follow. RTF is elapsed wall time divided by clip duration. Values below one mean faster than playback.

| Fixture | Model | Seconds | RTF | Transcript |
| --- | --- | ---: | ---: | --- |
| speech_tts_en_0 | Base | 40 | 5.52 | Today we will learn how a sliding window works in an array problem. |
| speech_extra_hi_1 | Swift | 8.99 | 1.24 | Aaj ham sikhenge ki aire mein sliding window kaise kaam karti hai. |
| speech_extra_hinglish_1 | Swift | 6.45 | 0.61 | To guys, aaj ham dekhenge ki sliding window kaise kaam karti hai aur time complexity kaise reduce hoti hai. |
| speech_tts_en_1 | Base | 4.94 | 0.71 | The loop adds the new element and subtracts the element that leaves the window |
| speech_extra_hi_2 | Swift | 5.58 | 0.59 | Recursion ka matlab hai ki koi function khud ko tab tak bulaata hai jab tak base case na aa jaen. |
| speech_extra_hinglish_2 | Swift | 5.42 | 0.56 | Yahaan loop mein ham naya element add karte hain aur puraana element subtract kar dete hain samajhaaya. |
| speech_tts_en_4 | Base | 6.1 | 0.84 | Recursion means that a function calls itself until it reaches a base case. |

All 40 English reference words matched after normalizing case and punctuation. The two Hinglish clips had 7 edits over 37 reference words (18.9% literal word error rate), including Roman spelling variants. Hindi produced Roman text but had errors such as “aire” for “array”. Hindi reference strings in the fixture generator were corrupted, so no Hindi WER is claimed. These results cover only this small set. The Hindi and English override runs took 4.97 s and 20.80 s. The first automatic request included startup. The benchmark overlapped other machine activity.

## Lecture test

Windows SAPI synthesized an English lesson on sliding windows and consecutive library visitor counts in RAM. It played through NVIDIA Broadcast at an existing endpoint level of zero. The test harness selected the player automatically, then captured it by process loopback and used the same VAD, worker and store as the desktop. The first attempt lost its runner connection after the 431-second reading. Its 118 leftover synthetic JSON rows were verified by source and removed.


The next run selected the player after 0.82 s and played 655.89 s of speech. It processed all 36 chunks with zero failures and zero queue drops and saved 180 segments. The harness then threw when the player exited, before its final timestamp, packet and file assertions. The app now handles a completed source closing as a normal capture end. The later desktop test confirmed it kept running after the player exited. This run averaged about 7.9% of total CPU across 12 logical processors, with peak worker working set about 332 MiB. Worker priority was raised to Normal during parts of this test, including after the worker restarted.

## Windows desktop language switch

The desktop candidate loaded both models from the local cache and automatically selected the same PowerShell audio player for four recordings. Playback went through the NVIDIA Broadcast virtual output at zero volume. The test kept the existing volume and endpoint settings.

| Order | Recording | Detected | Model | Stored segments |
| --- | --- | --- | --- | ---: |
| 1 | English | en | Base | 4 |
| 2 | Hindi | hi | Swift | 2 |
| 3 | Hinglish | hi | Swift | 2 |
| 4 | English | en | Base | 3 |

All 11 JSON files had the correct source, a positive-duration timestamp range and expiry exactly 24 hours after their start. The ranges did not overlap and no gap or interruption flags were set. The directory watcher saw 11 temporary JSON writes. The final folder contained 11 JSON files. The tested transcript store contained no raw audio files.

Swift produced Roman-script Hindi and Hinglish and retained the general meaning. It garbled some words, especially in the short final segment of each non-English clip. Base missed the first word during capture startup and later garbled a short technical phrase. The repeat English pass transcribed the main sentence correctly.

Captured speech took 1.71 to 39.00 s to reach disk. Cold startup caused the longest wait. Hindi and Hinglish segments took 2.42 to 5.51 s in this run. Combined working set sampled from the desktop and worker peaked at about 522 MiB, with a worker peak of about 426 MiB. The two processes averaged about 3.4% total machine CPU from start to the first sample with all 11 writes. The desktop remained responsive in every sample and after the player exited. Input latency in other applications was outside the measurements.

Physical headphones and normal-account transcript writes still require a live device and account check. The isolated transcript directory exercised the same persistence path with a different root. The worker requires both models in the local cache or supplied via local paths.


## Rebuild after desktop changes

The latest source built in Release with zero warnings and errors. All 89 desktop checks passed. The packaged playback worker matched the previous candidate byte for byte. A fresh run against it passed seven automatic routes and two model overrides. The short English fixtures matched 40 of 40 reference words. The two Hinglish fixtures again had seven edits over 37 reference words. The first English request took 27.41 s for 7.25 s of audio. The other requests took 4.48 to 5.73 s and ran at 0.47 to 0.79 times playback duration.

The physical Realtek speaker and virtual NVIDIA Broadcast output were active. Windows listed the headphone endpoints as unplugged or not present.

## Completed lecture rerun and release verification

The fresh Release pipeline passed the full synthetic English lecture on the zero-volume route. It selected the player after 1.62 s. Of 655.89 s of generated speech, the first through last transcript timestamps spanned 652.28 s. The largest gap between consecutive segments was 0.99 s. All 35 chunks completed, with zero failed chunks, zero queue drops, zero dropped capture packets and zero wrong-source segments. The store saved 180 segments. No unexpected files were observed. The capture-to-file lag was 18.87 s at the 90th percentile and 25.70 s at the maximum. Average host-plus-worker CPU was about 3.25% of the machine's 12 logical processors. Peak worker working set was 335.5 MiB. Combined sampled working set reached 364.3 MiB. The harness verified timestamp coverage and routing. It did not score every word of the English lecture.

The verified Release build replaced the previous Release folder. Seven file hashes matched the candidate, including the executable, inference scripts and Python binary. The previous Release was preserved at Hearly_Testing\routed-candidate\PreviousRelease. The app launched from its Release folder and responded. At startup it deleted a synthetic transcript dated 25 hours earlier and preserved all 11 recent transcripts in the isolated store. The controlled-clock tests separately verified the exact 24-hour boundary.

A playback check on the promoted executable sent 11.42 s of synthesized English speech through the physical Realtek speaker at reduced clip amplitude. Hearly found the player and saved three English segments using Base. The second and third sentences matched. The first segment dropped the opening words "Today we will" while the app acquired the source. The playback test kept the speaker and system volume settings as they were.

The launched app is using the isolated transcript store because the runner could not create the normal Windows LocalAppData transcript directory. Starting the same executable without the test environment variable selects the normal directory.


## Screenshot engine Step 0

- The Windows host has no window image capture, frame history, OCR, screenshot upload preference or production vision request. The Settings UI screenshot harness renders Settings pages for its own tests. Typed and transcribed questions currently reach DemoQuestionFlow.
- CapturePermissions uses case-insensitive executable paths or package family IDs. The desktop policy checks setup, pause, Windows lock and suspend, and the saved choice. Audio discovery reports an AudioSource with PID, UTC process start time and label, plus a process root hint and meter data. The root hint can rank audio but cannot identify a browser tab or window.
- QuestionContext keeps the foreground HWND, PID, process name, title and DateTimeOffset in UTC. Alt+X wakes a non-activating capsule before taking the snapshot, then the typed composer explicitly activates it. The cold launcher snapshots before showing the composer. A snapshot taken with Hearly foreground can reuse the previous context. Step 1 needs a fresh invocation target separate from conversational context and must validate the window and process lifetime again. These focus findings come from the source paths.
- The shared capture coordinator will live in the WPF host. Automatic capture will follow the existing active monitor after it reports that loopback started, with the current app choice and monitor generation checked before publishing any frame. Stop notifications will come from source switch/exit, monitor failures, the common interruption path for revocation, pause, lock and suspend, and host shutdown. Resolve all usable top-level windows before starting or taking another frame. With two plausible browser windows, return window_ambiguous.
- The request-scoped path will use the invocation target and start at the common typed/spoken question boundary when screen intent is classified. It has its own cancellation and expiry and can run alongside another app's automatic source. Ordinary questions will take no fresh frame.
- The speech detector converts WASAPI QPC-based chunk times into UTC before STT. Transcript rows carry a GUID, AudioSource, capture-session GUID and UTC start/end as DateTimeOffset. Automatic frames will carry a stable ID and the same app, audio source and session identity. WGC capture time will use the same QPC-to-UTC mapping so OCR and provider completion cannot shift its timestamp.
- Read-only baseline on 12 December 2026. The running Release executable was responsive in desktop session 1, SHA-256 69C4CBD7C67AB5A8E8A995C6D9039099E93DDC01B787B8E154276D47B313DFC1. The roaming Hearly folder contained settings.json. The local Hearly folder contained Stt and no Transcripts directory. The existing isolated acceptance store contained 14 transcript JSON rows. The running executable and stores were left in place. Source startup loads the app policy before the first audio poll and schedules transcript cleanup immediately and every 30 seconds. A fresh launch is a separate acceptance check.

## App choice review and automatic playback

The isolated Release build compiled with zero warnings and errors. The desktop suite passed five added regressions covering preselected defaults without a saved grant, saving the reviewed choice, restart, a missing store and an empty completed setup. The Windows inventory returned Brave, Chrome, Edge, Firefox and packaged Teams as defaults. The automated desktop harness exercised the real setup, offer and Settings windows with two distinct synthetic players on the existing zero-volume NVIDIA Broadcast endpoint. During setup and before the user approved the player, it saved zero transcripts. It showed one offer, then saved local transcripts from the allowed player. The second, louder player saved zero transcripts. After live revocation, the approved player's count stopped increasing for the six-second observation window and reloading its permission showed it off. These runs used an isolated profile.

The stop-path rebuild passed all 105 desktop component checks and all 44 Listen checks. A visible test window had accepted input during the first rerun, so the acceptance harness now keeps its WPF windows non-interactive while using the app's own controls. The corrected live run verified no permission file before Finish setup, one valid offer, no grant or transcript for the louder concurrent player, and a new capture-session ID after moving the same allowed process from NVIDIA Broadcast to Realtek. Revocation under continued playback again stopped new rows and persisted. The test changed only the synthetic player's route. Physical headphones and a hardware disconnect were outside this run.

The adjacent Clicky references contain GDI monitor capture. Hearly's screenshot plan requires an explicitly validated HWND and Windows Graphics Capture, so the reference image capture paths are outside the integration.

## Screenshot engine Step 1

In an isolated Chrome profile, one real Chrome window resolved to its HWND and process identity. A second window from the same Chrome profile returned window_ambiguous. Restoring the saved explicit target chose the original HWND while the second window was open. Closing the original made its saved target unavailable. The still-open window remained independently valid. The harness also rejected its own WPF host and accepted a separate silent editor. A layered editor with Windows capture exclusion set was rejected. The first normal Chrome launch in a clean profile did not expose the fixture. Initializing it in app mode and opening the second fixture as a normal window produced the intended test. The initial unlayered protected fixture did not expose its affinity to the validator. The layered fixture verified the Windows exclusion and its rejection. These checks validate target identity. They did not take a screenshot or exercise a model provider.

## Screenshot engine Step 2

The isolated Release build used Windows Graphics Capture for the exact HWND. On the live editor, captured BGRA dimensions matched the buffer length, the frame timestamp fell within the current capture interval, and the expected editor colors were present. The in-memory developer preview showed the legible editor marker and its semicolon. Chrome fixtures captured the expected slide and synthetic HTML5 video pixels from their corresponding windows. The editor resized and restored with the same HWND, minimizing returned no frame, and disposing a captured frame cleared the owned pixel bytes. The app and tests target the Windows 10 SDK contract for the projected capture APIs. These checks did not force a graphics driver reset or change monitor DPI.

## Screenshot engine Step 3

The live Windows harness coupled a speaking test window to an allowed loopback session. Its automatic frame carried the same PID, window owner and capture-session ID as the saved transcript. A separate silent editor returned one request-scoped image while that player remained the automatic audio source. The louder unapproved player remained off. After revocation, neither automatic frame events nor transcript writes continued during the six-second observation interval. This exercised the shared one-shot request path directly. Natural-language intent, Alt+X and model handoff remain subsequent steps.

## Screenshot engine Step 4

The Windows acceptance fixture changed slides without keyboard or mouse input. Periodic candidates contained both observed slide colors. A real keypress and wheel event over the verified fixture generated TypingPaused and ScrollSettled candidates, respectively. A first run could not obtain test-window focus. Activating the isolated fixture resolved it. The passing run recorded 35 candidate frames and a mean check duration of 283.5 ms, including target resolution and capture. Revocation stopped both transcript writes and candidate events during the six-second observation. Duplicate history and motion evaluation belong to Step 5.

## Screenshot engine Step 5

The Windows editor test started with an unpunctuated code line and added just a semicolon. Four unchanged captures left one retained frame. The first changed capture waited for stability, and the next retained the edit as a distinct frame alongside the original. The moving Chrome presenter first produced three retained frames for twelve changed candidates. Expanding the motion region and requiring more stability for larger local changes reduced the final result to one retained frame across twelve changed candidates. The live speech and slide fixture separately kept exactly two history rows across two slide states. That run captured 16 candidates at a mean of 134.4 ms and again passed typing, scrolling and revocation. Dark editor themes and multiple DPI settings remain outside these measurements.

## Screenshot engine Step 6

Installed Windows OCR indexed the real editor identifier and Chrome lecture title with the original frame ID, app ID, capture-session GUID, timestamp, and word boxes. Both editor rows were searchable within 409 ms, and the lecture row within 167 ms, measured from queueing to discovery during polling. The editor OCR preserved the semicolon in this run and misread the equals sign, so punctuation remains unverified. A controlled clock confirmed that the local text-only JSON and search entries expire at 24 hours from capture. The bounded OCR queue carries frame metadata and reads retained image bytes only when the worker needs them. This run used Windows OCR provenance alone.

## Screenshot engine Step 7

A real editor frame and its request and history copies were readable two seconds before the original five-minute deadline. The timer cleared all three owned pixel arrays without a history read. At five minutes plus 500 ms the frame, history, and copies were unavailable, and the isolated evidence directory contained no screenshot files. Controlled-clock tests also exercised byte eviction and the exact five-minute read boundary. OCR has a bounded metadata queue and clears its working bitmap when recognition ends. This run exercised idle expiry. Hardware sleep, and provider cancellation or failure, remain later acceptance checks.

## Explicit screen-question provider integration

The typed and spoken question handlers now route explicit current-screen requests through the saved foreground window. A separate tray preference enables screenshot uploads and is off by default. The route uses GEMINI_API_KEY and HEARLY_VISION_MODEL and keeps the capture outside automatic frame history. It does not change app listening permissions. Generic, negated and historical requests do not take a fresh image.

The Release test build passed 121 checks. A local HTTP stub inspected the Gemini request and confirmed one JPEG and the question. A screen-only answer returned without a transcript. The success, cancellation and provider-failure cases cleared the request pixels. These checks used a stub response, not a hosted model. The combined live rerun reached the app permission offer, then automatic approval review blocked the run because an external Visual Studio telemetry request could disclose build or environment metadata. The earlier native lifecycle and real five-minute pixel expiry results above still apply to their tested builds. The combined Alt+X and hosted-provider test and Release cutover remain open. The previous installed executable was preserved.

## Screenshot engine Step 8

The retrieval harness selected the two real semicolon frames in capture order using the original capture session and timestamps. The fixture query about a rolling range aggregate matched the speech about a sliding window sum and selected only that session's images. A relative-time query, a blocked-app query, and a five-minute boundary check passed. At the boundary, the screenshot list was empty while the original OCR and transcript evidence remained available. The test inspected frame IDs and the reason for each match before making any model request. Paraphrase matching currently uses lexical matches and a small set of equivalent technical terms.

## Screenshot engine Step 9

The local adapter stub inspected exactly one lossless PNG, the invocation HWND, and its request-scoped source ID. The teaching request contained grounded facts and the same source ID, with the pixel buffer already cleared. Success, provider rejection, cancellation, and the adapter's configured timeout cleared the one-time pixels. With no eligible image or text, the adapter made no request. The upload preference defaults off and is presented in Privacy settings.

The configured Gemini and Groq path also answered the synthetic silent editor fixture correctly. It named hearlyScreenMarker and the value 712, and the request frame cleared. The live provider exercise used no transcript. The prior live audio fixture separately verified that taking a silent editor image does not take over another app's loopback. The release exercise combines these paths.

## Screenshot engine Step 10 and release cutover

On 13 December 2026 the Release solution built with zero warnings and errors. The fresh production Apps screen preselected Chrome, accepted edits before capture started, and saved the reviewed choice. Native Alt+X registration was released by the prior process and passed the registration and reuse test.

A real Chrome window played the speech fixture and Hearly retrieved that window's screenshot from the same capture session as the local transcript. An editor that was silent and explicitly disabled for automatic capture was focused before Alt+X. The configured vision and teaching providers returned hearlyScreenMarker and 712 while Chrome remained the only automatic visual source. The first combined answer took 25.66 seconds. The upgrade rerun took 15.05 seconds. Mean candidate check times during those runs were 231.2 ms and 220.5 ms. The Hearly host peaked at 376.9 MiB and 347.6 MiB, excluding Chrome and the local speech worker.

The upgraded test profile preserved the existing transcript files byte for byte and retained completed setup and the saved Chrome block on restart. After deliberately re-enabling Chrome in that profile, one minute of a static slide produced 60 candidates and one retained frame. Hearly host CPU averaged 3.15% of the machine's logical CPU capacity over the measured segment. The real tray pause stopped candidates, and resume started a fresh capture session for the approved window. Opening a second Chrome window stopped new automatic candidates without changing audio ownership. Closing it restored capture of the original window. Revoking Chrome in production Settings again stopped frames and persisted the block. The separate live editor run retained both the semicolon and plus edits as distinct changes. The local stub request check inspected image count, invocation HWND and the request source ID before the configured provider run.

The real application launched and responded from windows/src/Hearly.App/bin/Release/screen-engine-20261213/Hearly.App.exe. The released app DLL SHA-256 was 375F7FEF1D59C7E3565B4337A142C59CB7222189D77282C246066E13E512D35E. The previous executable stayed available, the user preference file matched its pre-launch hash, and the verified per-user sign-in entry points to the new Release. The existing local speech runtime was present. No new headset endpoint was available. Physical sleep/resume, a forced graphics-device reset and additional display scaling configurations were not exercised. The five-minute check covered real idle expiry, and device rerouting was verified with the virtual NVIDIA Broadcast and Realtek speaker endpoints.

## Live Settings app switch retest

The production Settings > Apps switch was exercised against the deployed Release assemblies in an isolated profile. A newly observed desktop app was already playing synthetic speech. Windows reported an active audio signal, while Hearly had zero screenshot candidates, retained frames, or transcript rows during the off interval. Turning the switch on produced the first screenshot after 3.72 seconds without restarting either process. The pixels, window handle, and owning PID matched the fixture. The retained image and local transcript shared the same capture session ID. Turning the switch off stopped new screenshots and transcript writes while the same process kept playing. Turning it back on started a new session that retained another image. Restarting Hearly with that saved choice enabled capture again without touching the switch.

## Two enabled apps and source handoff retest

The deployed Release assemblies were exercised with two separately enabled Windows apps playing synthetic audio through the existing zero-volume test endpoint. Windows meters confirmed both signals before each valid handoff. Hearly stayed on the first source while both played. From the fixture's confirmed stop action to the first retained screenshot of the second app, stopping playback with the first window still open took 3.83 seconds with the speech fixture and 0.85 and 0.72 seconds in the steady-signal reruns. Closing the first app took 0.75 and 2.20 seconds. When the first app kept its audio stream open and supplied silence, the handoff took 30.93 seconds. Each second-app screenshot matched the second app's distinct pixels, HWND and PID, was retained under a new capture-session ID, and was followed by another capture from that same window. A run with speech gaps was excluded because simultaneous signals could not be confirmed.

## 48-hour audio transcript retention

13 December 2026. The earlier 24-hour transcript tests describe the previous build. Audio transcript text and metadata now expire exactly 48 hours after the start of the captured segment. Screen pixels still expire after five minutes and detected screen text after 24 hours.

An isolated controlled-clock test loaded the newly compiled JSON storage library. It verified the saved 48-hour timestamp, reopened a demo JSON carrying the old 24-hour metadata at age 25 hours, and verified that the transcript was present until one tick before 48 hours. At the boundary, startup-style cleanup removed the file and rejected a late replay. An in-memory SQLite test ran the actual schema and migration SQL, preserved existing transcript and search rows past 24 hours, and deleted the row and its search entry exactly at 48 hours. Reapplying the migration made no further changes.

Automatic review stopped the broader desktop build and test command after detecting an attempted Visual Studio telemetry upload. The storage checks above completed separately without a hosted service. The active executable was left in place.

## Playback source hold and visibility

The app source changes add a 30-second hold after detected speech and retain the verified app if Windows briefly omits its audio session. A stale speech state can no longer keep the capture open if fresh audio stops. Visibility is split into Audio and Auto screenshots, and Listen only to lets the user select an approved browser. Foreground chooses the initial playing app in Automatic, with no automatic switch from an active lecture during short pauses.

Isolated checks exercised a foreground lecture alongside a louder player, focus changes, two- and five-second source disappearance, loss of the verified hold, and the 30-second timing boundary. Automatic review stopped the full desktop build because of an attempted Visual Studio telemetry upload. The new tray and screenshot status have not been tested in a running desktop build. The installed executable was not replaced.

## 48-hour screenshot and OCR retention

13 December 2026. The new Release candidate keeps unique automatic screenshots and their OCR for up to 48 hours from capture. A 1 GiB image archive evicts the oldest screenshots when full. The existing 64 MiB cache and five-minute pixel lifetime in RAM still apply. Explicit screen questions use a fresh image for the request only.

In an isolated profile, a real Windows Graphics Capture frame reopened pixel-for-pixel at a simulated age of 26 hours. The controlled-clock checks verified duplicate exclusion, retrieval before expiry, image and OCR removal at the 48-hour boundary, oldest-first eviction, and exclusion of request-only images. The live editor checks retained a stable semicolon edit with distinct before and after frames and exercised Windows OCR.

The historical vision adapter test sent one archived image with the expected window and source IDs to a local test endpoint. The test compared the retrieved pixels with the capture bytes before encoding and verified that the staged pixel buffer was cleared after the request. The App and Settings UI checks passed in Release. The installed executable was left in place.

## Gnani for spoken questions

The tray optionally enables Gnani for finalized microphone questions. The local provider remains the default. A configured key is read from GNANI_API_KEY. Gnani receives an in-memory WAV at 16 kHz, mono, signed 16-bit PCM. Questions over 30 seconds and failed hosted requests use the local provider. Playback capture and wake-word checks keep their existing local paths.

A local HTTP stub passed request shape, language hints, Roman-script output settings, success, fallback after HTTP 503, over-length rejection and pre-cancellation checks against the production adapter. A live Gnani request and desktop deployment were outside this verification.

## Quiet automatic screenshot capture

13 December 2026. Automatic capture reuses a Windows Graphics Capture session for checks on the same window. The capture session excludes the cursor. Windows still owns the capture outline. A changed window size closes the older session so the next check can capture at the new size.

Live desktop checks verified that two successive samples left pointer position and foreground focus unchanged. A stable semicolon edit produced distinct retained before and after frames with local OCR. Capture resumed on the same HWND after resizing, and the one-time capture checks still passed resize, minimize and restore. The Release solution built without warnings or errors and the new desktop process was responsive after launch.

## Fast foreground playback handoff

The 30-second hold still covers pauses when no eligible foreground replacement starts playing. While the current source is quiet or the speech detector is ready and reports no voice, an approved foreground source with sustained audio can take over after 750 ms of observed activity. The app matches the foreground browser process to its audio renderer even when it is the only audible session. Audible ongoing speech, a background-only candidate, an unapproved app and a different pinned app preserve the current behavior.

The source-selection suite passed 40 isolated checks, including the simulated Spotify-to-Brave handoff, an audible no-voice source, interrupted focus, and loss of approval or the verified hold. The end-to-end WASAPI switch time and deployed desktop were not exercised by this test.

## Transcript-linked automatic screenshots

13 December 2026. A saved transcript opens a three-second automatic screenshot window for the same enabled app and capture session. A transcript ending ten or more seconds earlier does not authorize a current screenshot. Explicit screen capture still uses the requested foreground window and stays outside automatic history.

The Release solution and App checks passed. In an isolated production Settings test with a real Windows playback endpoint, the first screenshot arrived 13.04 seconds after enabling the speech fixture. Its pixels, PID and HWND matched the player, and the transcript for that session was already saved. Turning the switch off stopped both writes and turning it back on started a fresh session. The same enabled player was restarted with instrumental audio. Windows reported an active signal and the eight-second observation produced zero transcripts and zero automatic screenshot candidates. In that interval an explicit capture returned the disabled silent editor's pixels and added nothing to automatic history. The model-adapter test separately verified that the explicit route sends exactly one image to the local test endpoint. The verified Release executable launched in the desktop session.

## Fast handoff Release build

A fresh offline MSBuild run with cached dependencies compiled Hearly.App in Release. The candidate is in Hearly_Testing\Hearly-Fast-Handoff-Release\bin\Hearly.App\release. Seven checks against the compiled Listen assembly covered the foreground Spotify-to-Brave handoff, the 750 ms boundary, continued speech, playback with no detected voice and the 48-hour transcript setting. The executable, app and audio assemblies and both local worker scripts were present. The running app was left in place. The actual Spotify-to-Brave interruption time was outside the simulated checks.

## Live Spotify and YouTube foreground check

13 December 2026. The deployed transcript-linked Release ran with Spotify and Microsoft Edge both allowed in an isolated profile. Native Spotify played music and a single Edge window played MIT's Algorithms and Computation lecture on YouTube. During the 72-second run, Windows probes recorded 41 samples with both audio signals present and Spotify in the foreground. Hearly saved five Edge transcript rows and two screenshots of the exact lecture HWND. Both screenshots shared the lecture's audio capture session, OCR read the lecture title, and the nearest foreground and playback samples were within half a second of each frame. The frame timestamps were 5.25 and 2.95 seconds after the most recent matching transcript segment ended. Spotify produced zero transcript rows and zero screenshots.

In the separate Chrome trial, there were two Chrome windows and Hearly saved eight lecture transcript rows and zero screenshots. The capture resolver treats multiple same-app windows as ambiguous.

## Chrome window routing and lecture quality

13 December 2026. Automatic selection now filters windows by the verified audio process tree. When several Chromium windows share that tree, the engine checks native tab audio and selection state, handles the label Chrome adds for memory usage, and verifies the target again after capturing. If several tabs are playing in the same process or the playing tab is in the background of its window, the resolver skips the screenshot. Foreground changes can still redirect an unconfirmed source. A short pause in a transcribed lecture no longer hands capture to foreground Spotify, and a competing source gets a chance when the current app goes 30 seconds without transcript output.

The first speech chunk is capped at ten seconds. Later chunks keep the twenty-second cap. After the first saved transcript, ongoing speech can stage useful frames for up to 45 seconds in the existing byte-bounded cache. Those frames enter history and OCR only after an overlapping transcript interval is saved. A saved frame can still serve as the comparison baseline after its RAM copy expires.

### Live evidence

- The first YouTube rerun used the lecture window and a silent window in the same Chrome process, with native Spotify playing in front. Chrome supplied all 16 transcript rows and the one retained screenshot. The screenshot HWND matched the lecture window and Windows reported both audio signals with Spotify in front at that frame. The 94-word excerpt aligned to the official MIT transcript with 7.45% word error. It had five substitutions and two insertions. This score covers the captured excerpt.
- In the complete controlled lecture, both apps were allowed and Chrome used one profile with two windows. The test profile kept the renderer active for covered windows. Hearly saved ten screenshots for ten known slides, with one image per slide and no Spotify image. OCR identified all ten markers and every image matched the lecture HWND and audio session. Six archive timestamps were independently verified with both audio signals and Spotify in the foreground. The other slides include the opening before Spotify playback and a short playback gap near the end. All 37 saved transcript rows came from one Chrome source. The 388-word narration scored 3.61% word error with 11 substitutions, one deletion and two insertions, using case- and punctuation-normalized words.
- The default fully covered Chrome trial produced one distinct slide image while lecture speech continued. The exact screenshot target stayed correct. Independent one-shot captures returned the same old slide, confirming the stale pixels were already present before comparison, OCR or storage. Chromium documents that it can stop rendering a fully covered window. The ten-slide test measures coverage while live pixels are available.

The Release solution built with no warnings or errors. Regression checks cover verified lecture hold through pauses, a stale speech activity sample, matching transcript intervals for staged screenshots, pending image expiry and deduplication after RAM cache expiry.

The final Release retest used ordinary Chrome in the isolated profile, with two windows sharing the Chrome process and both apps enabled. The 90-second run observed 66 one-second samples with both audio sources and Spotify in front. Hearly archived one distinct screenshot from the exact YouTube lecture window and saved 18 Chrome transcript rows. The screenshot had four nearby transcript rows in the same capture session. The nearest foreground and audio sample confirmed both streams and foreground Spotify. No Spotify image or transcript was saved. Against the 105-word aligned excerpt from the MIT transcript, Hearly saved 110 normalized words with 9.52% word error (five substitutions and five insertions), including one proper-name error. The 154 App checks and 22 explicit screenshot and local model-adapter checks passed. The verified Release launched and the existing Windows sign-in entry points to it.

## Groq for spoken questions

Hearly offers Groq as a second opt-in hosted provider for finalized microphone questions. It reuses GROQ_API_KEY and calls Whisper Large V3 Turbo with a Hearly spelling hint. Gnani and Groq are mutually exclusive. Local transcription remains the default and handles over-limit questions and hosted failures. Playback and wake-word recognition are unchanged.

An offline HTTP stub verified the endpoint, bearer header, WAV payload, model and spelling hint, response parsing, local fallback and PCM disposal. The existing Gnani adapter checks also passed after sharing the WAV encoder. Live hosted transcription and accuracy remain unverified.

## Smaller saved screenshots

14 December 2026. When a new automatic screenshot would exceed 1 MB after compression, Hearly tries saving it at 85 percent of its original width and height. It keeps the smaller encoding and preserves the original capture dimensions and identity in metadata. The working cache still supplies the original pixels to OCR and live change detection. Historic image reads use the archived dimensions.

The Release build passed with no warnings or errors. The 168 App checks and 22 screen-model checks passed, including the resized image round trip, original OCR pixels and deduplication against the archive after the RAM copy expires.

## 24-hour image retention and disk headroom

14 December 2026. Screenshots expire 24 hours after capture and the archive keeps at most 256 MiB, with oldest images removed first. Automatic image saves pause when the next write would leave less than 512 MiB free and retry on a later eligible capture. Audio transcripts and detected screen text each expire 48 hours after capture. History, Privacy and app setup display the split retention.

The Release build and App, Settings, screen model and live editor checks passed. A controlled clock verified physical startup cleanup and the exact 24-hour image boundary while OCR remained searchable until 48 hours. An injected free-space reading verified write refusal and recovery without filling the drive. The updated Release launched and responded.
