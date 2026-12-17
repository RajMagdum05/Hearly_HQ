// Model output contract. A superset of the GPT-6 Sol planner format
// (Hearly-Animation-Engine/HEARLY_MODEL_COMPARISON_PROMPT.md): every Sol lesson is valid here.

export type Role = 'focus' | 'in' | 'out' | 'wrong' | 'good' | 'note';

export interface Action {
  op: string;
  id?: string;
  kind?: string;
  content?: string | string[];
  below?: string;
  right_of?: string;
  in?: string;
  row?: string;
  range?: [number, number];
  level?: number; // fill: height of the surface above the baseline
  object?: string;
  role?: Role;
  from?: string;
  to?: string;
  label?: string;
  target?: string;
  text?: string;
  title?: string;
  on?: string; // a word of `say` the action lands on
  next?: number;
  end?: 'open' | 'closed'; // numberline with a range: how its end is drawn // row: index of the cell that comes next (drawn dashed)
}

export interface Segment {
  say: string;
  actions: Action[];
  if_target_missing?: { target: string; say: string; actions: Action[] };
}

export interface Beat { id: string; evidence?: string[]; segments: Segment[] }

export interface Lesson {
  status: 'answer' | 'clarify' | 'insufficient';
  mode: 'voice' | 'quiet';
  title?: string;
  beats: Beat[];
}

export interface Box { x: number; y: number; w: number; h: number }

export interface LiveTarget extends Box {
  label?: string;
  goneAt?: number; // seconds into the turn when the screen changes and the target is lost
}

export interface Scenario {
  id: string;
  windowTitle: string;
  screen?: string;            // image of the app window (1010x700 at x30 y30)
  screenLines?: { text: string; x: number; y: number; size?: number; color?: string; id?: string }[];
  targets: Record<string, LiveTarget>;
  learner?: string;           // label on learner bubbles
  source?: string;            // notepad footer text
  evidence?: string[];        // ids the planner was given
}

export interface Turn { question: string; lesson: Lesson; missing?: string[]; source?: string }

export interface Conversation {
  name: string;
  model: string;
  scenario: Scenario;
  turns: Turn[];
}
