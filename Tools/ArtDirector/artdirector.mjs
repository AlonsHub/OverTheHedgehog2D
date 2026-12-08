#!/usr/bin/env node
// Bridge to Codex (the Codex app's command-line copy, logged in with the studio's ChatGPT account) so Claude Code
// can consult it as the project's Art Director and have it draw 2D assets. Lives outside Assets/ so Unity never
// imports it. No API key: Codex uses its own login.
//
// Usage:
//   node Tools/ArtDirector/artdirector.mjs direct "<question or brief>" [--images a.png,b.png] [--thread <file>]
//   node Tools/ArtDirector/artdirector.mjs image "<prompt>" --out <path.png> [--screen green|magenta] [--ref a.png,b.png]
//
// direct: Codex answers as Art Director (it reads STYLE_GUIDE.md itself) and changes no files. --images attaches
//   pictures to the question. --thread keeps a conversation: the file holds Codex's session id; a missing file
//   starts a new session and stores its id, an existing one continues that session.
// image: Codex draws one picture with its image tool. --screen draws it on a flat chroma screen (magenta for
//   anything with green in it, else green) and keys it to a transparent PNG with the studio's chroma-key.py;
//   without --screen the picture is kept opaque (backgrounds). --ref passes existing PNGs to match.
//   The generator never honours an exact size: trim and resample afterwards.
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawn, execFileSync } from "node:child_process";

const STYLE_GUIDE = "Tools/ArtDirector/STYLE_GUIDE.md";
const CHROMA_KEY = path.join(os.homedir(), ".studio", "tools", "chroma-key.py");
const SCREENS = { green: "#00FF00", magenta: "#FF00FF" };
const CAP_MINUTES = 40;

const ROLE = `You are the Art Director of "Over The Hedgehog 2D", a 2D Unity game (this repo). Read ${STYLE_GUIDE} first: it is the agreed style. Be concise and decisive.`;

function fail(message) {
  console.error(`artdirector: ${message}`);
  process.exit(1);
}

function parseArgs(argv) {
  const out = { _: [] };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a.startsWith("--")) {
      const k = a.slice(2);
      const next = argv[i + 1];
      if (next === undefined || next.startsWith("--")) out[k] = true;
      else { out[k] = next; i++; }
    } else out._.push(a);
  }
  return out;
}

//comma list of existing files, resolved; a flag given without a value is a mistake, not "none"
function fileList(opts, name) {
  if (opts[name] === undefined) return [];
  if (opts[name] === true) fail(`--${name} needs a comma-separated list of files`);
  const files = String(opts[name]).split(",").map((p) => p.trim()).filter(Boolean).map((p) => path.resolve(p));
  for (const f of files) if (!fs.existsSync(f)) fail(`--${name}: no such file ${f}`);
  return files;
}

//the Codex CLI: on the path if installed with npm, else the copy inside the newest Codex app package
function codexPath() {
  try {
    const found = execFileSync(process.platform === "win32" ? "where" : "which", ["codex"], { encoding: "utf8", stdio: ["ignore", "pipe", "ignore"] })
      .split(/\r?\n/).map((s) => s.trim()).filter(Boolean);
    const exe = found.find((p) => p.toLowerCase().endsWith(".exe")) ?? (process.platform === "win32" ? null : found[0]);
    if (exe) return exe;
  } catch {
    //not on the path: look for the app
  }
  //the app's folder can't be listed, but Windows' package registry knows where the installed version lives
  if (process.platform === "win32") {
    let location = "";
    try {
      location = execFileSync("powershell", ["-NoProfile", "-Command", "(Get-AppxPackage -Name OpenAI.Codex).InstallLocation"], { encoding: "utf8", stdio: ["ignore", "pipe", "ignore"] }).trim();
    } catch {
      //no such package
    }
    const exe = location ? path.join(location, "app", "resources", "codex.exe") : null;
    if (exe && fs.existsSync(exe)) return exe;
  }
  fail("Codex not found: install the Codex app (or `npm i -g @openai/codex`) and log in with `codex login`");
}

//runs one Codex turn with no stdin; returns its final message and the session id it printed
function runCodex(args) {
  const replyFile = path.join(os.tmpdir(), `artdirector-${process.pid}-${Date.now()}.md`);
  const child = spawn(codexPath(), [...args.slice(0, -1), "-o", replyFile, "--", args.at(-1)], {
    cwd: process.cwd(),
    stdio: ["ignore", "pipe", "pipe"],
    windowsHide: true,
  });
  let log = "";
  child.stdout.on("data", (d) => { log += d; });
  child.stderr.on("data", (d) => { log += d; });
  const cap = setTimeout(() => {
    child.kill();
    fail(`Codex ran past ${CAP_MINUTES} minutes and was stopped. Last output:\n${log.split(/\r?\n/).slice(-20).join("\n")}`);
  }, CAP_MINUTES * 60_000);
  return new Promise((resolve) => {
    child.on("error", (e) => fail(`could not start Codex (${e.message})`));
    child.on("close", (code) => {
      clearTimeout(cap);
      if (code !== 0 || !fs.existsSync(replyFile))
        fail(`Codex exited with code ${code} and no reply. Last output:\n${log.split(/\r?\n/).slice(-20).join("\n")}`);
      const reply = fs.readFileSync(replyFile, "utf8").trim();
      fs.rmSync(replyFile);
      resolve({ reply, session: log.match(/session id:\s*([0-9a-f-]{36})/i)?.[1] ?? null });
    });
  });
}

async function direct(question, opts) {
  if (opts.thread === true) fail("--thread needs a file path");
  const threadFile = typeof opts.thread === "string" ? path.resolve(opts.thread) : null;
  const images = fileList(opts, "images").flatMap((f) => ["-i", f]);
  const session = threadFile && fs.existsSync(threadFile) ? fs.readFileSync(threadFile, "utf8").trim() : null;
  const text = `${session ? "" : ROLE + "\n"}This is a consultation: do not create, edit or delete any file, do not run git, do not generate images. Reply with direction.\n\n${question}`;
  const args = session ? ["exec", "resume", ...images, session, text] : ["exec", "-C", process.cwd(), ...images, text];
  const { reply, session: started } = await runCodex(args);
  if (threadFile && !session) {
    if (!started) fail("Codex printed no session id, so the thread could not be stored");
    fs.mkdirSync(path.dirname(threadFile), { recursive: true });
    fs.writeFileSync(threadFile, started);
  }
  process.stdout.write(reply + "\n");
}

async function image(prompt, opts) {
  if (typeof opts.out !== "string") fail("image needs --out <path.png>");
  const out = path.resolve(opts.out);
  if (path.extname(out).toLowerCase() !== ".png") fail(`--out must be a .png, got ${out}`);
  if (opts.screen !== undefined && !(opts.screen in SCREENS)) fail(`--screen must be green or magenta, got ${opts.screen}`);
  const screen = opts.screen === undefined ? null : SCREENS[opts.screen];
  const refs = fileList(opts, "ref");
  const work = fs.mkdtempSync(path.join(os.tmpdir(), "artdirector-"));
  const raw = path.join(work, "raw.png");

  const text = [
    ROLE,
    "Draw ONE picture with your image generation tool and save it untouched (no resizing, no edits) to:",
    raw,
    "Files only: do not change anything else, do not commit.",
    refs.length ? `Use these existing pictures as references, in this order: ${refs.join(", ")}` : "",
    screen ? `Draw the piece on a perfectly flat solid ${screen} chroma screen filling everything outside it, no shadow or glow on the screen, the whole piece inside the canvas with margin.` : "",
    "", "The picture:", prompt,
  ].filter((l) => l !== "").join("\n");
  const { reply } = await runCodex(["exec", "-C", process.cwd(), text]);
  if (!fs.existsSync(raw)) fail(`Codex did not save the picture to ${raw}. Its reply:\n${reply}`);

  fs.mkdirSync(path.dirname(out), { recursive: true });
  if (screen) {
    execFileSync("python", ["-E", CHROMA_KEY, work, raw], { stdio: "inherit" });
    fs.copyFileSync(path.join(work, "raw-keyed.png"), out);
  } else fs.copyFileSync(raw, out);
  fs.rmSync(work, { recursive: true });
  console.log(`Saved ${out}`);
}

const args = parseArgs(process.argv.slice(2));
const [cmd, ...rest] = args._;
const text = rest.join(" ");

if (cmd === "direct" && text) await direct(text, args);
else if (cmd === "image" && text) await image(text, args);
else fail('usage:\n  direct "<brief>" [--images a.png,b.png] [--thread <file>]\n  image "<prompt>" --out <path.png> [--screen green|magenta] [--ref a.png,b.png]');
