// Collects every lesson (generated, saved Sol outputs, authored fixtures) into harness/runs.js.
import fs from 'node:fs';
import { POOL, toScenario } from '../scenarios/random-pool.mjs';
const REF = JSON.parse(fs.readFileSync('scenarios/reference.json', 'utf8'));
const REFS = JSON.parse(fs.readFileSync('../../Local/Hearly-Animation-Engine/Vision-Path-Benchmark/codex-model-test/refs/scenes.json', 'utf8'));
const qOf = s => (s.match(/Question[^:]*: (.*)/) ?? [, ''])[1];
const scenarioOf = id => REF[id] ?? toScenario(POOL.find(p => p.id === id));
const missingOf = (id, input) => /No live targets|screen has changed/.test(input ?? '') ? Object.keys(scenarioOf(id).targets) : [];
const runs = [];
// authored fixtures (reference content written in the lesson format)
for (const f of fs.existsSync('fixtures') ? fs.readdirSync('fixtures') : []) {
  const fx = JSON.parse(fs.readFileSync('fixtures/' + f, 'utf8'));
  runs.push({ name: `fixture · ${fx.case}`, model: 'authored', scenario: scenarioOf(fx.case), turns: fx.turns });
}
// generated
for (const f of fs.readdirSync('lessons').filter(f => f.endsWith('.json')).sort()) {
  const g = JSON.parse(fs.readFileSync('lessons/' + f, 'utf8'));
  if (g.turns.some(t => !t.lesson)) { console.log('skip (no JSON):', f); continue; }
  runs.push({ name: `${g.model} · ${g.case}`, model: g.model, scenario: scenarioOf(g.case), turns: g.turns.map(t => ({ question: t.question, lesson: t.lesson, missing: missingOf(g.case, t.input) })) });
}
// saved GPT-6 Sol outputs from the earlier Codex test (original 7-op prompt)
const saved = fs.readFileSync('../../Local/Hearly-Animation-Engine/Vision-Path-Benchmark/codex-model-test/results/refscenes.jsonl', 'utf8').trim().split('\n').map(JSON.parse);
for (const model of ['gpt-6-sol', 'gpt-6.2-sol']) for (const sc of REFS) {
  const t = saved.filter(r => r.model === model && r.scene === sc.id && r.lesson);
  if (t.length < 2) continue;
  const id = sc.id.split('-').slice(0, 2).join('-');
  runs.push({ name: `${model} (saved, original prompt) · ${id}`, model, scenario: REF[id], turns: [{ question: qOf(sc.input), lesson: t.find(r => r.turn === 1).lesson, missing: [] }, { question: qOf(sc.follow), lesson: t.find(r => r.turn === 2).lesson, missing: missingOf(id, sc.follow) }] });
}
fs.writeFileSync('harness/runs.js', 'window.RUNS = ' + JSON.stringify(runs) + ';\n');
console.log(runs.length, 'runs');
