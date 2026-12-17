# Hearly website: design requirements and notes

**Status:** living notepad. Not a final spec. Tick boxes, fill `[FILL]` / `[DECIDE]`, and add notes as you go.
**Last updated:** 2026-12-17

Same rules as the rest of the social folder: `05_Approved_Product_Info/PRODUCT_FACTS.md` is the source of truth for what the site may claim. If this doc and PRODUCT_FACTS disagree, PRODUCT_FACTS wins.

## What's in this folder
| | |
|---|---|
| `WEBSITE_DESIGN_REQUIREMENTS.md` | this doc |
| `notepad-screenshots/` | real screenshots of the Hearly notepad UI, captured from the actual React component in the repo (`Hearly-For-Windows/Hearly-Shared/notepad-ui`). Shows Ready, Listening, a step-by-step answer, and the follow-up state, in dark and light. |
| `concept-sketch-frames/` | hand-drawn "sketchbook teaching" concept frames (scene: "why did that number leave?"). **Concept / in development** — not a live product screen. |
| `demo-clips/hearly-teaching-demo-concept.mp4` | a recorded walkthrough of the sketchbook-teaching idea (notepad drawing alongside a lecture). **Concept reference, not cleared to post** — needs your OK before it goes on the site, same as anything in `04_Demo_Footage/Raw`. |

---

## 1. What the site is for
| | Item | Notes |
|---|---|---|
| [ ] | **Main job of the site** | Suggested: get Windows students to **request a beta invite**. Everything else supports that one button. `[DECIDE]` |
| [x] | **One-line pitch** (hero headline) | Approved one-liner: "Missed a step? Press Alt+X and ask." |
| [x] | **Sub-line** | "Hearly helps you understand what you missed while watching a lecture on your laptop." (approved) |
| [ ] | **Primary button text** | e.g. "Request an invite" or "Join the waitlist". Wording is still `[CONFIRM]` in PRODUCT_FACTS. |
| [ ] | **Secondary action** | e.g. "Watch the 30-second demo" (scrolls to video) |

## 2. Who it's for
Students and self-learners watching recorded lectures/tutorials on a **Windows laptop**. Not yet: Mac, phone, teachers, companies — say "Windows" clearly so the wrong audience isn't misled.

## 3. Pages (v1)
Keep it to one strong landing page plus the essentials.

| | Page | Needed for launch? |
|---|---|---|
| [ ] | **Home / landing** (one long scrolling page) | Yes |
| [ ] | **Privacy policy** | Yes, if the site collects emails |
| [ ] | **Thank-you page** after signup | Yes |
| [ ] | Terms | Probably |
| [ ] | Download page | Later (when beta opens) |
| [ ] | Press kit | Later |

## 4. Home page, section by section
| # | Section | What it shows | Status |
|---|---|---|---|
| 1 | **Hero** | Headline, sub-line, invite button, Windows badge, product visual | Needs final headline + hero visual |
| 2 | **The moment** | "40 minutes into a lecture, you miss one step…" | [ ] |
| 3 | **How it works** | Missed a step → press **Alt+X** and ask → explained step by step | Can use `notepad-screenshots/` |
| 4 | **Real demo** | Short clip of the product in use | No cleared footage yet (see part 6) |
| 5 | **The notepad answer** | How the step-by-step answer looks | `notepad-screenshots/` ready to use |
| 6 | **Where it helps** | Lectures (main), maybe coding/physics/Excel | `[DECIDE]` |
| 7 | **Coming soon** (optional) | Sketchbook/drawing teaching mode, labelled **in development** | `concept-sketch-frames/` ready, needs the "in development" tag |
| 8 | **Privacy in one line** | What Hearly uses, stored or not | Sentence still TBD |
| 9 | **FAQ** | Windows version, free?, beta date, Mac? | From PRODUCT_FACTS |
| 10 | **Final call to action** | Repeat the invite button | |
| 11 | **Footer** | Logo, socials, contact email, privacy, © year | |

## 5. Brand and visual design
| | Item | Answer |
|---|---|---|
| [x] | Look | Dark, minimal, calm — belongs next to the app |
| [x] | Finish | **Matte and crisp.** No glossy, glow, gradient or 3D/shiny styling |
| [x] | Background | `#0B0D0C`. Raised cards `#1C201F`, hover `#242927` |
| [x] | Accent | Lime `#C5F04A`, **one lime thing per screen**. Text on lime `#10140A` |
| [x] | Text | Primary `#F2F4F1`, secondary `#A6ADA8`, small print `#6E756F` |
| [ ] | Logo | `02_Brand/Logo/Source/` still has the **old** mark. Copy the new matte squircle logo in from `Hearly-For-Windows\branding\hearly-logo` before the site ships. |
| [ ] | Web font | Segoe UI Variable isn't licensed off Windows. Use **Inter** (already used in the reel/carousel drafts) or Geist. `[DECIDE]`: **[WEB FONT: ___]** |
| [ ] | Motion | Subtle fade/rise on scroll; respect "reduce motion" |

## 6. Notepad: how it works and what to show
This is Hearly's answer view, and it's the strongest "proof" visual for the site. There's a real, working UI for it already (simulated lifecycle, no live AI yet) at `Hearly-For-Windows/Hearly-Shared/notepad-ui` — the screenshots in `notepad-screenshots/` came straight from running it.

**How it works, in order (put this on the site as 3–4 beats):**
1. **Ready** — "Ask about what's on your screen." Tap **Alt+X** to type, hold to talk, double-tap for hands-free.
2. **Listening** — holding Alt+X shows a live meter and a 60-second cap, with "Release Alt+X to send."
3. **Responding** — the question appears, then the answer streams in as short, plain sentences tied to what was on screen (e.g. "From VS Code · sliding_window.py · just now").
4. **Follow-up** — you can ask again right there; the notepad keeps the thread.

**Visual design (from `Hearly-Docs/design/HEARLY_DESIGN_SPEC.md`, §6.2):**
- The notepad is a real glass window: Windows Acrylic blur, a dark tint, a 1px light "rim," and fine grain so it never looks flat.
- Reading mode (what's in `notepad-screenshots/`): one column, 24px title, 15/23 body, no boxes around the text — the type does the work.
- A second mode, **sketchbook teaching** (§6.2b), has Hearly hand-draw the answer — boxes, arrows, a circled result — on paper-style canvas, in sync with narration. This is further out: `concept-sketch-frames/` shows the intended look. **Label it "in development" / "concept" anywhere it appears on the site.**

**What to use where:**
- [ ] "How it works" section → 2–3 of the `notepad-screenshots/` (Ready, Listening, Answer)
- [ ] "The notepad answer" section → the full-answer screenshot, large
- [ ] "Coming soon" section (optional, your call) → 1–2 `concept-sketch-frames/`, clearly tagged concept
- [ ] Demo clip → `demo-clips/hearly-teaching-demo-concept.mp4` is the only demo-shaped footage that exists right now. It is **not cleared to post** (it's a concept reference, same status as anything in `04_Demo_Footage/Raw`). Either get your OK on it, or record a real hero clip per `01_Brief/FOUNDER_CHECKLIST.md` section B before launch.

## 7. Technical requirements
| | Requirement | Notes |
|---|---|---|
| [ ] | Responsive | phone, tablet, laptop — most visitors arrive from Instagram on a phone even though the app is Windows-only |
| [ ] | Fast | compress images (WebP/AVIF), lazy-load video, self-host the font |
| [ ] | Accessible | contrast, alt text, keyboard nav, video captions, reduced-motion support |
| [ ] | SEO basics | title, meta description, Open Graph image, sitemap, robots.txt |
| [ ] | Signup form | email only. Where do emails go? `[DECIDE]` (Google Form / Tally / Mailchimp / small backend) |
| [ ] | Analytics | privacy-friendly (Plausible / Vercel / Netlify analytics) |
| [ ] | Domain | `[FILL]` |
| [ ] | Hosting | `[DECIDE]` — Vercel or Netlify suggested |
| [ ] | Contact email | `[FILL]` |

## 8. What the site must not say (from PRODUCT_FACTS)
- Don't show the sketchbook/drawing teaching mode as working — it's **in development**: "we're building" / "coming soon" only.
- No made-up numbers, prices, "free," user counts, accuracy or speed claims.
- No launch date or signup link until confirmed ("Windows beta, 23 Dec" in the social drafts is still waiting on your OK).
- No overclaims ("never miss anything," "always right," "revolutionary").
- No comparisons with other products without your OK.
- Nothing about what's recorded or stored until the privacy sentence is approved.

## 9. Decisions only you can make
- Main goal and button wording (invite vs waitlist), domain name, beta date to show
- Which features are Live (fill the `[CONFIRM]`s in PRODUCT_FACTS first)
- Approved privacy sentence, price/free status, or leave both off
- Tease the sketchbook teaching mode on the site, or not — and with which `concept-sketch-frames/`
- Whether `demo-clips/hearly-teaching-demo-concept.mp4` can be used (as a tagged concept) or the site waits for real footage
- Web font, where signup emails are stored, supported Windows versions

## 10. Notes
- [add anything here]
