// Asks a planner model for lessons: the 8 reference scenes (same inputs as the Codex test)
// plus scenarios picked at random from scenarios/random-pool.mjs. Two turns each.
// Usage: node tools/generate.mjs gemini [nRandom]     (key from GEMINI_API_KEY)
//        node tools/generate.mjs codex  [nRandom]     (GPT-6 Sol through the Codex app)
import fs from 'node:fs';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { POOL, toInput } from '../scenarios/random-pool.mjs';

const which = process.argv[2] ?? 'gemini';
const nRandom = Number(process.argv[3] ?? 3);
const PROMPT = fs.readFileSync('prompts/planner.md', 'utf8');
const REFS = JSON.parse(fs.readFileSync('../../Local/Hearly-Animation-Engine/Vision-Path-Benchmark/codex-model-test/refs/scenes.json', 'utf8'));
const GEM_MODEL = process.env.GEM_MODEL ?? 'gemini-3.8-flash';
const CODEX = 'C:/Program Files/WindowsApps/OpenAI.Codex_26.1212.5370.0_x64__2p2nqsd0c76g0/app/resources/codex.exe';

const parse = text => { const t = (text ?? '').trim().replace(/^```(?:json)?\s*/, '').replace(/```\s*$/, ''); try { return JSON.parse(t); } catch { const m = t.match(/\{[\s\S]*\}/); try { return m ? JSON.parse(m[0]) : null; } catch { return null; } } };

async function gemini(history) {
  const t0 = Date.now();
  const res = await fetch(`https://generativelanguage.googleapis.com/v1beta/models/${GEM_MODEL}:generateContent`, {
    method: 'POST', headers: { 'content-type': 'application/json', 'x-goog-api-key': process.env.GEMINI_API_KEY },
    body: JSON.stringify({ systemInstruction: { parts: [{ text: PROMPT }] }, contents: history, generationConfig: { responseMimeType: 'application/json', temperature: 0.4 } }),
  });
  const j = await res.json();
  const text = j.candidates?.[0]?.content?.parts?.map(p => p.text ?? '').join('') ?? '';
  return { text, ms: Date.now() - t0, error: j.error?.message };
}
function codex(prompt) {
  return new Promise(resolve => {
    const t0 = Date.now();
    const args = ['exec', '--ignore-user-config', '--skip-git-repo-check', '-s', 'read-only', '-m', 'gpt-6-sol', '-c', 'model_reasoning_effort=low', '--json', '--ephemeral', '-C', path.resolve('.tmp/empty'), '-'];
    const ch = spawn(CODEX, args, { stdio: ['pipe', 'pipe', 'pipe'], cwd: path.resolve('.tmp/empty') });
    let buf = '', text = '', error = null;
    ch.stdout.on('data', d => { buf += d; let i; while ((i = buf.indexOf('\n')) >= 0) { const l = buf.slice(0, i); buf = buf.slice(i + 1); try { const ev = JSON.parse(l); if (ev.item?.type === 'agent_message') text = ev.item.text; if (ev.type === 'error' || ev.type === 'turn.failed') error = ev.message ?? ev.error?.message; } catch {} } });
    ch.on('close', () => resolve({ text, ms: Date.now() - t0, error }));
    ch.stdin.end(prompt);
  });
}
const WRAP = 'You are a plain text model inside a test. Do not run commands or use tools. Reply with only the JSON object.\n\n';

async function run(caseId, input1, follow, q1, q2) {
  const turns = [];
  if (which === 'gemini') {
    const h = [{ role: 'user', parts: [{ text: input1 }] }];
    const r1 = await gemini(h);
    turns.push({ question: q1, input: input1, ms: r1.ms, error: r1.error, lesson: parse(r1.text), raw: r1.text });
    h.push({ role: 'model', parts: [{ text: r1.text }] }, { role: 'user', parts: [{ text: follow }] });
    const r2 = await gemini(h);
    turns.push({ question: q2, input: follow, ms: r2.ms, error: r2.error, lesson: parse(r2.text), raw: r2.text });
  } else {
    const r1 = await codex(WRAP + PROMPT + '\n\n=== INPUT ===\n' + input1);
    turns.push({ question: q1, input: input1, ms: r1.ms, error: r1.error, lesson: parse(r1.text), raw: r1.text });
    const r2 = await codex(WRAP + PROMPT + '\n\n=== EARLIER TURN ===\n' + input1 + '\nYour answer: ' + r1.text + '\n\n=== FOLLOW-UP INPUT ===\n' + follow);
    turns.push({ question: q2, input: follow, ms: r2.ms, error: r2.error, lesson: parse(r2.text), raw: r2.text });
  }
  const out = { model: which === 'gemini' ? GEM_MODEL : 'gpt-6-sol (extended prompt)', case: caseId, turns };
  fs.writeFileSync(`lessons/${which}__${caseId}.json`, JSON.stringify(out, null, 1));
  console.log(caseId, turns.map(t => `${t.ms}ms ${t.lesson ? 'ok' : 'NO JSON ' + (t.error ?? '')}`).join(' | '));
}

const qOf = s => (s.match(/Question[^:]*: (.*)/) ?? [, ''])[1];
const only = process.env.ONLY;
for (const sc of REFS) {
  const id = sc.id.split('-').slice(0, 2).join('-');
  if (only && !only.split(',').includes(id)) continue;
  await run(id, sc.input, sc.follow, qOf(sc.input), qOf(sc.follow));
}
// random picks, logged so the run can be repeated
const picks = [...POOL].sort(() => Math.random() - 0.5).slice(0, nRandom);
console.log('random picks:', picks.map(p => p.id).join(', '));
for (const p of picks) if (!only) await run(p.id, toInput(p), toInput(p, true), p.question, p.follow);
