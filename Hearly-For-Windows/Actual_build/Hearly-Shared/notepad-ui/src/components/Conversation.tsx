import type { LifecycleState, Turn } from "../lifecycle/machine";
import type { QuestionRequest } from "../contract/types";

const secs = (ms: number) => `0:${String(Math.round(ms / 1000)).padStart(2, "0")}`;

function Question({ request }: { request: QuestionRequest }) {
  return (
    <div className="q" data-testid="question">
      {request.inputType === "text" ? (
        request.text
      ) : (
        <span className="q__voice">
          Voice question · {secs(request.audioRef?.durationMs ?? 0)} <em>(simulated, not transcribed)</em>
        </span>
      )}
    </div>
  );
}

/**
 * Minimal lesson text for the lifecycle stage. The glass reading view and the
 * sketchbook are separate, later components; this only proves the states.
 */
function Lesson({ turn, active, stepIndex }: { turn: Turn; active: boolean; stepIndex: number }) {
  const { lesson } = turn;
  return (
    <article className="lesson" aria-label={lesson.title}>
      <h3>{lesson.title}</h3>
      {lesson.source && (
        <span className="src src--inline">
          From {lesson.source.app}
          {lesson.source.detail ? ` · ${lesson.source.detail}` : ""}
          {lesson.source.when ? ` · ${lesson.source.when}` : ""}
        </span>
      )}
      <p className="lesson__answer">{lesson.answer}</p>
      <ol className="beats">
        {lesson.steps.map((s, i) => {
          const state = !active ? "past" : i < stepIndex ? "past" : i === stepIndex ? "now" : "next";
          if (state === "next") return null;
          return (
            <li key={s.id} className={`beat beat--${state}`} aria-current={state === "now" ? "step" : undefined}>
              {s.display ?? s.say}
            </li>
          );
        })}
      </ol>
      <p className="lesson__meta">
        Simulated lesson{lesson.exampleIsIllustrative ? " · illustrative example" : ""}
        {lesson.mode === "sketch" ? " · sketch view not built yet" : ""}
        {turn.warnings.length ? ` · ${turn.warnings.length} validation warning(s)` : ""}
      </p>
    </article>
  );
}

export function Conversation({ state }: { state: LifecycleState }) {
  const last = state.conversation.length - 1;
  return (
    <div className="conv">
      {state.conversation.map((turn, i) => (
        <div key={turn.request.requestId} className="turn">
          <Question request={turn.request} />
          <Lesson turn={turn} active={i === last && state.phase === "responding"} stepIndex={state.stepIndex} />
        </div>
      ))}
      {state.pending && (state.phase === "processing" || state.phase === "error") && (
        <div className="turn">
          <Question request={state.pending} />
          {state.phase === "processing" && (
            <p className="thinking">
              <span className="shimmer">Processing</span>
            </p>
          )}
        </div>
      )}
    </div>
  );
}
