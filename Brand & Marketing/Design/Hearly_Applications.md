# Hearly Applications

## The experience we want

A student watching a lecture, a developer following a walkthrough and a teammate listening to a meeting have something in common. They can name the moment they lost the thread, even when they cannot name the concept. Pressing Alt+X and saying “Why did she do that?” should be enough to start.

Hearly’s distinctive teaching choice is to **pick up the explanation at the exact point where the user got stuck**. Show the line, slide or spoken statement that prompted the question. Make one change visible. Explain its consequence. Give the user a way back into what they were doing. Sometimes that takes three sentences. Sometimes it takes a drawing and a turn for the learner to try.

The eight scenes below are illustrative scripts for the intended experience. The names, dialogue, times, and example content are fictional. The spoken lines and drawings describe product targets that can be used for demos and acceptance checks.

## 1. The learner zones out during a lecture

**What happens.** A learner is watching a sliding-window tutorial in Brave. They understand adding three numbers, look away to answer a message, and return to a slide showing a box around 4, 3 and 5. The teacher is already comparing sums. Rewinding would mean guessing where understanding stopped.

**What they ask.** “I zoned out for the last minute. How did we get to 12?”

**What Hearly needs.** Retrieve the recent explanation from the active lecture and the slide states on either side of the window moving. The example array is [2, 4, 3, 5]. The first three numbers sum to 9.

**How it teaches.** Start with “The box moved one place right. The 2 left and the 5 entered, so the old total of 9 became 12.” On the notepad, draw the four numbers once. Slide a bracket one position, dim the outgoing 2 and underline the incoming 5 as each is mentioned. Write “9 − 2 + 5 = 12.” Close with “You’re caught up. She’s now checking whether 12 is the largest window sum.” A source chip takes the learner back to the matching moment when available.

**What success looks like.** The learner can rejoin the current slide knowing what changed and why. If they ask only “What did I miss?”, give the short update first and let them choose the worked example.

## 2. The learner heard every word but missed the reasoning

**What happens.** The same learner sees two overlapping boxes on a paused slide. They heard the instructor say “subtract the outgoing value” but cannot explain why the middle numbers disappear from the calculation.

**What they ask.** “Samajh nahi aaya. Why are we subtracting only the first number?”

**How it teaches.** Keep the instructor’s own numbers. Say “Look at 4 and 3. They’re inside both boxes, so the old total already counts them.” Highlight just those two cells if the slide is still visible. Then point to the 2 and say “This is the only value we owe back.” On the notepad, write the old and new sums on separate lines and line up the shared terms. If the video moves on, continue on the notepad using the captured example. A short follow-up can use the learner’s language: “Agar next value 6 hai, which value leaves this time?” Let the learner answer before revealing that 4 leaves.

**What success looks like.** They can predict the next update. A generic definition of a sliding window would leave their actual question unanswered. If the relevant numbers cannot be read, use the verified transcript and clearly introduce any new numbers as Hearly’s own example.

## 3. A developer asks about a silent editor

**What happens.** A tutorial is speaking in Chrome. The developer has switched to their own VS Code window and is looking at a loop that prints one extra value. The editor is silent and disabled for automatic capture.

**What they ask.** With the editor in front, they press Alt+X. “Why does this print four times? I expected three.”

**How it teaches.** Use one fresh view of the editor that was in front at invocation. Suppose the visible loop starts at zero, runs while i <= 3 and increments by one. Say “Zero is your first turn through the loop. Three is also allowed by this condition.” Point to the equals sign while the same line is visible. On the notepad, reveal 0, 1, 2, 3 in time with four small marks. Then show the effect of changing the condition to i < 3. The user chooses whether to make the edit.

**What success looks like.** The answer explains the code on the developer’s screen even if the background lecture discusses something else. If the comparison operator is unreadable, ask the user to zoom or paste the line. A single uncertain character could reverse the explanation.

## 4. A learner remembers a moment but has forgotten its name

**What happens.** Twenty minutes after a recursion example, the learner remembers a staircase drawing and the instructor saying “we need somewhere to stop.” The current slide is about a different topic.

**What they ask.** “Earlier, why did she put that check at the top, when she drew the stairs?”

**How it teaches.** Search spoken wording and searchable screen text from the lecture, then match nearby frames by time. If the matching example was countdown(3) with a return at zero, say “You mean the staircase example. The check gives the last call a way to finish.” On the notepad, walk down 3 → 2 → 1 → 0, pause at the check, and then return up the same steps. Offer the timestamp so the learner can revisit the original wording.

**What success looks like.** The answer identifies the right past example and explains the role of its stopping condition. If two examples fit, ask “The countdown stairs or the folder diagram?” If only the transcript remains, identify the drawing as a reconstruction.

## 5. A teammate misses a decision during a call

**What happens.** In Teams, a designer inspects a mockup while colleagues discuss Friday’s release. One person suggests shipping invitations and export together. Later someone says “Let’s ship invitations Friday and leave export until QA signs off.” The designer returns attention to the call after the group has moved on.

**What they ask.** “Did we agree to ship export on Friday too?”

**How it teaches.** Start with the decision: “Friday was agreed for invitations. Export is waiting on QA.” If the user wants the reasoning, show two short moments on the notepad: the earlier proposal and the later agreement. Place “QA sign-off” beside export. Keep the response quiet and readable during the live call.

**What success looks like.** The designer can act on the agreement without interrupting the speaker. If only the proposal was captured, say that a final decision could not be confirmed. Include an owner or date only when the conversation supports it.

## 6. Someone asks a general question while working

**What happens.** A student opens a blank editor and wants an intuition for recursion before starting homework. They have no lecture or particular screen in mind.

**What they ask.** “Explain recursion with something I can picture.”

**How it teaches.** Use a new example. “Imagine opening a box. Inside is a smaller box, until one contains a key. Finding the key is your stopping rule.” Draw one box at a time on the notepad. Then connect the analogy to code: opening a smaller box is the next call, finding the key is the base case, and passing it back is the return. Offer one natural question: “What would happen if every box contained another box?” No screenshot or session history is needed for this exchange.

**What success looks like.** The learner can map each part of the story to the code. The animation earns its place by showing both the descent and the return.

## 7. A learner wants to check whether they can do it alone

**What happens.** The student feels the sliding-window explanation made sense but has only watched the teacher solve it.

**What they ask.** “Quiz me on this part.”

**How it teaches.** Use the section the student just studied. First ask which value leaves when the box moves right. Then ask why the overlapping values need no update. Finally change the numbers: “The old sum is 11. A 3 leaves and a 6 enters. What’s the new sum?” Wait for the learner before showing 14. If they answer 17, say “You counted the 6 coming in. Let’s look at the 3 that just left.” Animate only that missed step and let them try again.

**What success looks like.** A wrong answer leads to a specific correction. A learner who succeeds can move on immediately. The quiz is requested and draws from material actually covered.

## 8. A team member needs a recap after the meeting

**What happens.** A call ends and a teammate needs to update their task list. They remember several ideas but are unsure which were assigned. This differs from the mid-call question because they now want the whole session organized.

**What they ask.** “What do I need to remember from this meeting?”

**How it teaches.** Start with one sentence on the outcome. Build a small notepad with decisions, actions and open questions. For the example above, put invitations under Friday’s release and export under “Waiting on QA.” If someone explicitly volunteered to write release notes, attach that person to the task. If nobody agreed to chase QA, show “Owner unassigned.” Let the user inspect the supporting moment for a disputed item.

**What success looks like.** The teammate can distinguish commitments from discussion and knows what still needs clarification. A lecture recap uses topics and worked examples in the same space instead of forcing them into an action list.

## Teaching and evidence rules across these scenes

1. Start at the user’s point of confusion. A catch-up ends with where the speaker is now. An explanation ends when the user can understand or apply the step they asked about.
2. Point at an object only while its identity and position are still reliable. If the slide advances or the user scrolls, move the explanation onto the notepad. Keep the same numbers, wording and visual references so the learner can follow the transition.
3. Time each mark with the sentence that explains it. A highlight identifies an object, movement shows a change, and a brief pause gives the learner time to predict. A meeting decision may need only one line of text.
4. Keep the source clear. Distinguish the speaker’s words, visible screen content and Hearly’s own teaching examples. Offer time and app context for historical claims. If the evidence is missing or ambiguous, say precisely what can still be established.
5. Respect the context of the question. A historical question uses the enabled source and its retained evidence. An explicit screen question uses the invocation window. General teaching can proceed from the question alone.
6. Judge success by what the person can do next: rejoin the lecture, predict the next value, identify the exact condition, or carry out the agreed decision.

**First beta demonstration:** Use scenes 1, 2 and 3 in sequence. One learner loses the thread, catches up, asks why the method works, and then applies it in their own editor. This gives the team one continuous story against which to judge retrieval, grounding and teaching quality.

Project reference: [MVP build plan](../../Hearly-For-Windows/Docs/plans/MVP_BUILD_PLAN.md)
