// New scenarios that are not in the 8 references. tools/generate.mjs picks some at random.
// Targets are boxes around a substring of a screen line (Consolas, 0.55em per char).
const L = (text, i, color) => ({ text, x: 80, y: 140 + i * 46, size: 24, color });
export const POOL = [
  { id: 'r-binary', windowTitle: 'Number systems · lesson 3', lines: [L('Convert 1011 (base 2) to base 10', 0, '#f2d046'), L('1011 = 1·8 + 0·4 + 1·2 + 1·1', 2), L('     = 11', 3, '#43d3ea')],
    targets: { place_values: [1, '8 + 0·4 + 1·2 + 1·1', 'place values'], answer: [2, '11', 'the answer'] },
    question: 'Why is it 8 for the first 1?', follow: 'So what would 1111 be?', followMissing: [] },
  { id: 'r-sql-join', windowTitle: 'query.sql · shop-db', lines: [L('SELECT o.id, c.name', 0, '#c678dd'), L('FROM orders o', 1), L('LEFT JOIN customers c ON o.cust_id = c.id;', 2), L('-- result: 5 rows, 2 with name = NULL', 4, '#7f848e')],
    targets: { left_join: [2, 'LEFT JOIN', 'this join'], null_rows: [3, 'name = NULL', 'empty names'] },
    question: 'Why do two rows have NULL names?', follow: 'What if I use INNER JOIN instead?', followMissing: [] },
  { id: 'r-photosynthesis', windowTitle: 'Biology · Photosynthesis (video)', lines: [L('6CO2 + 6H2O  ->  C6H12O6 + 6O2', 1, '#f2d046'), L('light energy, in the chloroplast', 2, '#43d3ea')],
    targets: { equation: [0, '6CO2 + 6H2O  ->  C6H12O6 + 6O2', 'this equation'] }, goneAt: { equation: 4.0 },
    question: 'Where does the oxygen in O2 come from?', follow: 'So the CO2 oxygen goes into the sugar?', followMissing: ['equation'] },
  { id: 'r-git-merge', windowTitle: 'Terminal · my-app', lines: [L('$ git merge feature/login', 0), L('CONFLICT (content): Merge conflict in auth.js', 1, '#e06c75'), L('Automatic merge failed; fix conflicts and commit.', 2, '#e06c75')],
    targets: { conflict_line: [1, 'Merge conflict in auth.js', 'the conflict'] },
    question: 'What does this conflict mean?', follow: 'How do I decide which version to keep?', followMissing: [] },
  { id: 'r-recipe', windowTitle: 'Pancakes · serves 4', lines: [L('2 cups flour', 0), L('3 eggs', 1), L('1.5 cups milk', 2), L('Serves 4', 4, '#f2d046')],
    targets: { eggs: [1, '3 eggs', 'the eggs'] },
    question: 'How much of each do I need for 6 people?', follow: 'Can I just use 4 eggs?', followMissing: [] },
  { id: 'r-physics', windowTitle: 'Physics · Newton\'s second law', lines: [L('F = m · a', 0, '#f2d046'), L('m = 2 kg,  F = 10 N', 2), L('a = ?', 3, '#43d3ea')],
    targets: { formula: [0, 'F = m · a', 'the law'] },
    question: 'How do I get a from this?', follow: 'What if the mass doubles?', followMissing: [] },
];
export function toScenario(p) {
  const targets = {};
  for (const [id, [li, sub, label]] of Object.entries(p.targets)) {
    const l = p.lines[li], i = l.text.indexOf(sub), cw = l.size * 0.55;
    targets[id] = { x: Math.round(l.x + i * cw), y: Math.round(l.y - l.size * 0.85), w: Math.round(sub.length * cw), h: Math.round(l.size * 1.15), label, ...(p.goneAt?.[id] !== undefined ? { goneAt: p.goneAt[id] } : {}) };
  }
  return { id: p.id, windowTitle: p.windowTitle, screenLines: p.lines, targets, learner: 'Learner', source: p.windowTitle.split(' · ')[0], evidence: ['v1'] };
}
export function toInput(p, follow) {
  if (follow) return `Mode: voice\nQuestion: ${p.follow}\n` + (p.followMissing.length ? `The screen has changed. No live targets.` : `The screen is unchanged and the same live targets are verified.`);
  const sc = toScenario(p);
  return `Mode: voice\nQuestion: ${p.question}\nVision observation v1 (window "${p.windowTitle}", legible):\n` + p.lines.map(l => '  ' + l.text).join('\n') +
    `\nLive targets (verified${p.goneAt ? '; the video may move on mid-sentence' : ''}): ` + Object.entries(p.targets).map(([id, [li, sub]]) => `${id} = "${sub}"`).join('; ') + `.\nNotepad: empty.`;
}
