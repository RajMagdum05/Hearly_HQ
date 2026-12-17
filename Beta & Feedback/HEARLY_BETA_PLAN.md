# Hearly beta plan: model, request limits, usage and pricing

Decided on 16 Dec 2026. This covers the planner model, what each request sends, how usage is measured, the free and paid plans, and what to check before launch.

Rupee figures use our rough estimate of **₹1.2–1.5 per answer**. That estimate came from the earlier GPT‑6.2 Sol stress test. **Recheck every rupee number once you have GPT‑6 Sol's real API price** (see section 9).

---

## 1. Model and route

| Setting | Decision |
|---|---|
| Planner model | **`gpt-6-sol`** |
| Reasoning effort | **low**, set explicitly. The model's default is medium. |
| Vision route | **Direct**: send the retrieved frames and transcript straight to the planner. **No Gemini Flash vision step** on the live path. |
| Fallback | If the call errors or times out, retry **once** on `gpt-6.1-terra` at low effort. Never retry in a loop. |
| Streaming | On. Start speaking and drawing as soon as the first line arrives. |

**Why** (measured today through Codex on ChatGPT Plus, `Hearly-For-Windows/Docs/test-reports/animation/Vision-Path-Benchmark/CODEX_MODEL_ROUTE_RESULTS.md`):

| Model | Direct-route median time | Notes |
|---|---|---|
| GPT‑6 Sol | ~9.4 s | Fastest in every test. All lecture and screenshot questions correct. Passed the 4 comparison cases. Draws on the first line most often (11 of 12). On the 8 reference scenes, it matched your scripted explanations and marked the screen most often. |
| Terra | ~10.6 s | Just as accurate, about 1 s slower. Good fallback. |
| GPT‑6.2 Sol | ~13 s | Slowest, with no accuracy advantage. |

Adding Gemini made every model **5–6 s slower**. It failed 6 of 39 calls (503 errors and timeouts) and misread the deque columns once.

Codex timings include Codex's own overhead. Re-time GPT‑6 Sol on the real API with streaming inside the Windows app before calling the timings final.

---

## 2. Planner prompt rule to add (one time)

Add this line once to the "Teaching rules" section of the planner system prompt, under the live‑target rules:

> If a live target exists for the thing you name, mark it on that same line.

- The rule is part of the fixed system prompt. The app sends it automatically with every request, so nobody types it per question. It adds about 25 tokens.
- Keep the system prompt **identical on every call** and put it **first**, before the question, transcript and images. Prompt caching then makes the fixed ~1,600‑token part cheaper.

Known gaps against the 8 reference scenes, not fixed by this rule:
- There are no "your turn / predict" or quiz turns. The planner contract has no ask/predict action, so this needs a contract change later.
- Answers don't quote timestamps (for example 14:09).
- Answers are shorter: about 2 lines, against 3–5 in the references.

---

## 3. What each request sends (hard caps, enforced in app code)

The model can only use what the app sends, so these caps make sure **one question can never cost much**.

| Part | Cap | Approx. tokens |
|---|---|---|
| System prompt (planner prompt) | Fixed | ~1,600 (cached) |
| Frames | **Max 2** | ~1,700 each at Hearly's frame size |
| Transcript excerpts | **Max ~750 words** | ≤ ~1,000 |
| Follow-up history | Short note of what was said and drawn (object IDs and the last answer's lines), never the full chat | ≤ ~600 |
| Output | `max_output_tokens = 400` | answers are usually 120–290 |
| Reasoning effort | low | — |
| Retries | at most 1, on Terra | — |

**Worst case per question: about 6,500 input and 400 output tokens.** That's roughly two normal questions, never more.

### 3a. Frames (screenshots)

- **0 frames** when the transcript alone answers the question (meeting questions, "what did he say?"), or for a general question with nothing on screen.
- **1 frame by default**: the frame retrieval picked. That's the current screen for "this/now" questions, or the earlier frame for questions about something before.
- **2 frames** only for compare or transition questions ("what changed from X to Y"), one for each moment.
- **Never more than 2.** If retrieval wants 3 or more, it's picking badly.
- **Size:** send Hearly's frames as they are (1337 × 1048, about 1,700 tokens). Every model read them correctly at that size. **Don't downscale yet**: thin handwriting on lecture boards is the risk, and smaller sizes haven't been tested.
- **Crop** when the board or code area is known: remove the toolbar, webcam box and black borders. The webcam box alone is about 15–20% of YouTube frames.
- Image tokens depend on **pixel size, not file size**. Compressing harder, or converting to JPEG, saves nothing.

### 3b. Transcript

Picking the right lines matters more than sending more lines. In today's tests, 3–6 well‑chosen lines (about 50–100 words) were enough for every model to answer correctly.

| Question type | What to send | Words |
|---|---|---|
| One lecture moment ("why did he do that?") | Best‑matching line, plus about 45 s before and about 20 s after | ~200 (100–300) |
| Compare two moments | A short window around each moment | 200–450 |
| Meeting question ("did we agree / who owns") | Every line where the topic comes up. A proposal and its decision can be minutes apart. | 200–600 |
| Recap ("what did I miss?") | Short chunk summaries (built in the background) plus the exact decision and action lines | up to ~1,100 |
| General question, nothing on screen | Nothing | 0 |

Rules:
- Always keep **line IDs, timestamps and speaker names**.
- Order lines **by time**.
- Hard cap: **about 750 words** for normal questions.
- If the needed part isn't found, send less and let the model say what's missing. Don't dump a long transcript.

### 3c. Typical token use per question

| Question | Input | Output |
|---|---|---|
| Text only | ~2,000 | ~250 |
| 1 frame + ~200 words | ~3,500 | ~250 |
| 2 frames | ~5,000 | ~250 |
| Follow-up | add ~500–800 | — |

These figures come from Codex token reports with Codex's own overhead removed. The real API may count images slightly differently, so **log the `usage` field of every response**.

---

## 4. How usage is measured (cost‑based, not a question count)

A fixed question count is unfair, because a text question costs about half as much as a 2‑frame one. Hearly measures **real cost**, the same way HeyClicky and Claude do ("limited usage", "N× more usage").

1. Every API response returns exact token usage.
2. After each answer, the **server** calculates its cost:
   `cost = input_tokens × input_price + cached_tokens × cached_price + output_tokens × output_price`
3. The cost is subtracted from the user's budget. Budgets are kept in rupees, or in units where **1 unit = ₹0.10**. Users never see rupees or tokens.
4. **Before** a question starts, check the user has at least one worst‑case question left (**about ₹2**). If not, show the reset time.
5. **Failed or empty answers are not charged.**
6. Budgets live **on the server only**, never in the app, so nobody can change their own.
7. A fallback retry on Terra is charged at Terra's real cost. The user isn't charged twice for a failed first call.

---

## 5. Plans

### 5a. Free

| Part | Budget | Roughly |
|---|---|---|
| **Welcome week** (first 7 days after sign‑up) | **₹30** | 20–25 questions: enough to study 2–3 real lectures |
| **Free forever** (after week 1) | **₹6 per day**, resets at midnight IST, **max ₹25 per week** | 4–5 questions a day, 15–20 a week |

- Tied to **Google sign‑in**, not the device, so reinstalling gives nothing new.
- Why a daily refill rather than a one‑time 15: a one‑time trial runs out and people never come back. A daily refill makes Hearly part of every study day.

### 5b. ₹99 / month

| Cap | Budget |
|---|---|
| Per day | up to **₹25** |
| Per week | up to **₹30** |
| Per month | **₹80 hard ceiling** |

- ₹99 with 18% GST included is about ₹84, and the gateway takes about 2%, leaving **about ₹82**. The ₹80 ceiling means **a paid user can never cost more than they pay**.
- Show it as "N× more usage than free".
- **Optional top‑up:** for example **₹29** for an extra half month of usage, when a ₹99 user runs out. Heavy users then pay for their own use.

### 5c. Recruiter code

- **₹60 budget for 14 days** (about 40–50 questions).
- **One code per recruiter or company**, with an **expiry date** and a **use limit**, so a leaked code can't be used by hundreds of people. It also shows which recruiters actually tried Hearly.

### 5d. Referral

- **+₹10 budget** for both sides when a friend signs up. Classmates watch the same lectures, so this is growth that costs almost nothing.

---

## 6. What the user sees

- A usage bar: **"Today: 60% used · resets in 5h"**
- A hint: **"about 3 more questions left"** (remaining budget ÷ average question cost)
- A warning before running out (for example at 80%)
- At zero: **"Your next free usage arrives at midnight"**, not "limit reached", plus the referral offer and the ₹99 upgrade
- Follow‑ups use budget like any other question
- No token or rupee numbers shown to users

---

## 7. Expected cost (at ₹1.2–1.5 per answer)

| Who | Worst case | Realistic |
|---|---|---|
| New user, welcome week | ₹30 | less |
| Free user per month after week 1 | ~₹100 (weekly cap × 4.3) | ₹20–35 (studies 3–4 days a week) |
| 200 active free users per month | — | ₹5,000–7,000 |
| ₹99 user per month | ₹80 (hard ceiling) | ₹40–60 → profit |
| Recruiter | ₹60 | less |

---

## 8. Safety nets

- Set a **hard monthly spend limit in the OpenAI dashboard** (for example ₹8,000 for month 1).
- **Log for every question:** user, plan, number of frames, transcript words, input/cached/output tokens, real cost, model used, total time and time to first line.
- **After 2 weeks**, review real cost per user and per question type, then adjust the budgets (daily, weekly, welcome) from real data.
- If retrieval often sends 2 frames when 1 would do, fix retrieval before cutting budgets.

---

## 9. Must do before launch

1. **Look up the real `gpt-6-sol` API price** (input, cached input, output per 1M tokens) and redo every rupee number here. If it's cheaper than our estimate, the budgets can be more generous. If it's more expensive, keep the same structure with smaller budgets (for example ₹4 a day, ₹15 a week).
2. **Re‑time GPT‑6 Sol on the real API** with streaming inside the Windows app.
3. **Add the prompt rule** in section 2 and confirm the model marks the real screen more often.
4. **Build the caps** (section 3) and the **server‑side budget** (section 4) before opening sign‑ups.
5. Optional, once the Plus limit resets: test cropping and a smaller frame size on the 4 Sliding Window screenshots and the lecture frames, to see the token savings and whether answers stay correct.
6. Optional: run reference scenes 7 (quiz) and 8 (meeting recap), which haven't been tested yet.

---

## Sources

- Model and route results: `Hearly-For-Windows/Docs/test-reports/animation/Vision-Path-Benchmark/CODEX_MODEL_ROUTE_RESULTS.md`
- Raw runs: `Hearly-Local/Hearly-Animation-Engine/Vision-Path-Benchmark/codex-model-test/results/`
- HeyClicky's pricing, checked 16 Dec 2026 (heyclicky.com):
  - Free: daily usage that resets at midnight
  - Pro: $20/month, 50× free usage
  - Max: $100/month, 250× free usage
  - Heavier requests use more usage
  - Pro users can reset early for $10
  - Their exact formula isn't public.
