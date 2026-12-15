// node test/test.js   (after app/build.ps1)
// Packs dummy files with Aio.exe, checks the reader and matcher, then drops the .aio on a
// real page in headless Brave with the helper loaded. Temp files are removed at the end.
const assert = require("node:assert");
const fs = require("node:fs");
const http = require("node:http");
const os = require("node:os");
const path = require("node:path");
const { spawn, spawnSync } = require("node:child_process");
const AIO = require("../extension/core.js");

const root = path.join(__dirname, "..");
const work = fs.mkdtempSync(path.join(os.tmpdir(), "aio-test-"));
const at = (name) => path.join(work, name);
const exe = path.join(root, "app", "Aio.exe");
const aio = at("me.aio");
const pack = (...slots) => spawnSync(exe, ["--pack", aio, ...slots], { encoding: "utf8" });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

const PAGE = `<!doctype html><meta charset="utf-8"><style>body>*{display:block;margin:8px;height:60px;width:420px;border:1px solid}</style>
<label>Upload your photo <input id="a" type="file" accept="image/*"></label>
<div>Resume / CV<input id="b" type="file" accept=".pdf,.doc,.docx"></div>
<div>Portfolio<input id="c" type="file"></div>
<div id="zone">Profile picture: drop here</div>
<input id="d" type="file">
<div>Video intro<input id="e" type="file" accept="video/*"></div>
<div><label>Upload your resume</label><input id="sTest-uploadFile-candidateResume" type="file" accept=".docx, .rtf, .doc, .pdf" style="display:none"><button type="button">Upload File</button></div>
<script>
window.got = {};
for (const type of ["input", "change"])
  addEventListener(type, (e) => {
    const names = [...e.target.files].map((f) => f.name);
    got[e.target.id] = names;
    got.leak ||= names.some((n) => n.endsWith(".aio"));
  }, true);
zone.addEventListener("dragover", (e) => e.preventDefault());
zone.addEventListener("drop", (e) => { e.preventDefault(); got.zone = [...e.dataTransfer.files].map((f) => f.name); });
got.leak = false;
addEventListener("drop", (e) => (got.leak ||= [...e.dataTransfer.files].some((f) => f.name.endsWith(".aio"))), true);
</script>`;

async function main() {
  fs.writeFileSync(at("Me.png"), Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==", "base64"));
  fs.writeFileSync(at("My CV.pdf"), "%PDF-1.4 dummy");
  fs.writeFileSync(at("My CV.docx"), "PK dummy");
  fs.writeFileSync(at("Work.html"), "<h1>My work</h1>".repeat(50));
  fs.writeFileSync(at("Activity.docx"), "PK activity");

  const made = pack(`Photo=${at("Me.png")}`, `Resume=${at("My CV.pdf")}`, `Resume=${at("My CV.docx")}`, `Portfolio=${at("Work.html")}`, `Activity report=${at("Activity.docx")}`);
  assert.strictEqual(made.status, 0, made.stderr);

  const files = await AIO.read(new Blob([fs.readFileSync(aio)]));
  assert.deepStrictEqual(files.map((f) => f.file.name).sort(), ["Activity.docx", "Me.jpg", "Me.png", "My CV.docx", "My CV.pdf", "Work.html", "Work.pdf"]);
  assert.strictEqual(await files.find((f) => f.file.name === "My CV.pdf").file.text(), "%PDF-1.4 dummy");
  assert.strictEqual((await files.find((f) => f.file.name === "Work.pdf").file.text()).slice(0, 4), "%PDF");

  const name = (accept, text) => AIO.match(files, accept, text).pick?.file.name;
  assert.strictEqual(name("image/*", "Upload your photo"), "Me.jpg");
  assert.strictEqual(name("image/png", "Profile picture"), "Me.png");
  assert.strictEqual(name(".pdf,.doc,.docx", "Resume"), "My CV.pdf");
  assert.strictEqual(name(".docx", "sTest uploadFile candidateResume"), "My CV.docx");
  assert.strictEqual(name(".docx", "Upload your activity report"), "Activity.docx", "two DOCX files: the name decides");
  assert.strictEqual(name(".docx", ""), undefined, "a box that says nothing asks");
  assert.strictEqual(AIO.match(files, ".docx", "").choose.length, 2);
  assert.strictEqual(name(".doc,.docx", "Cover letter"), undefined, "never another file as a cover letter");
  assert.strictEqual(name("*/*", "Curriculum vitae"), "My CV.pdf");
  assert.strictEqual(name("image/jpg", "Photo"), "Me.jpg");
  assert.strictEqual(name("application/pdf", "Portfolio"), "Work.pdf");
  assert.strictEqual(name(".html", "Portfolio"), "Work.html");
  assert.strictEqual(name("", "Photograph release form"), undefined, "part of a word is not a match");
  assert.strictEqual(AIO.match(files, "video/*", "").choose.length, 0);
  const two = [{ item: "Report", ext: "pdf" }, { item: "Activity report", ext: "pdf" }];
  assert.deepStrictEqual(AIO.named(two, "Activity report"), ["Activity report"], "the longer name wins");

  // a .aio from the first version (three fixed places) still opens in both readers
  const v1 = at("v1.aio");
  const zipped = spawnSync("powershell.exe", ["-NoProfile", "-Command", `Add-Type -AssemblyName System.IO.Compression.FileSystem; $d='${at("v1")}'; New-Item -ItemType Directory "$d\\resume" | Out-Null; Set-Content "$d\\resume\\old.pdf" '%PDF old' -NoNewline; Set-Content "$d\\manifest.json" '{"version":1,"slots":{"resume":["resume/old.pdf"]}}' -NoNewline; $z=[IO.Compression.ZipFile]::Open('${v1}','Create'); foreach($n in 'manifest.json','resume/old.pdf'){ [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, "$d/$n", $n) | Out-Null }; $z.Dispose()`], { encoding: "utf8" });
  assert.ok(fs.existsSync(v1), zipped.stderr);
  const old = await AIO.read(new Blob([fs.readFileSync(v1)]));
  assert.deepStrictEqual(old.map((f) => [f.item, f.file.name]), [["Resume", "old.pdf"]]);
  // the Windows program reads it too
  const load = (file) =>
    spawnSync("powershell.exe", ["-NoProfile", "-Command", `$t=[Reflection.Assembly]::LoadFile('${exe}').GetType('Pack'); $r=$t.GetMethod('Load').Invoke($null,[object[]]@([string]'${file}',[string]'${at("loaded")}')); $r | ForEach-Object { '{0}={1}' -f $_.name, $_.files.Count }`], { encoding: "utf8" });
  const opened = load(v1);
  assert.strictEqual(opened.stdout.trim(), "Resume=1", opened.stderr);

  // a name with accents survives the trip from the program to the helper
  const accents = at("accents.aio");
  assert.strictEqual(spawnSync(exe, ["--pack", accents, `Currículum=${at("My CV.pdf")}`]).status, 0);
  const named = await AIO.read(new Blob([fs.readFileSync(accents)]));
  assert.deepStrictEqual(named.map((f) => [f.item, f.file.name]), [["Currículum", "My CV.pdf"]]);
  assert.deepStrictEqual(AIO.named([{ item: "File" }, { item: "Document 2" }], "Upload file or document"), [], "generic names never match");

  // the card pictures: a real PDF (the printed portfolio) and a photo
  for (const file of ["Work.pdf", "Me.png"]) {
    fs.writeFileSync(at("in" + path.extname(file)), Buffer.from(await files.find((f) => f.file.name === file).file.arrayBuffer()));
    const shown = spawnSync(exe, ["--preview", at("in" + path.extname(file)), at(file + ".thumb.png")], { encoding: "utf8" });
    assert.strictEqual(shown.status, 0, shown.stderr);
    assert.ok(fs.statSync(at(file + ".thumb.png")).size > 100);
  }
  console.log("pack + reader + matcher: OK");

  await browser();
  console.log("Brave drop test: OK");
}

async function browser() {
  const brave = path.join(process.env.ProgramFiles, "BraveSoftware/Brave-Browser/Application/brave.exe");
  const server = http.createServer((_, res) => res.end(PAGE)).listen(0, "127.0.0.1");
  const profile = at("profile");
  const child = spawn(brave, ["--headless=new", "--remote-debugging-port=0", `--user-data-dir=${profile}`, `--load-extension=${path.join(root, "extension")}`, "--no-first-run", "about:blank"], { stdio: "ignore" });
  let socket;
  try {
    const portFile = path.join(profile, "DevToolsActivePort");
    for (let i = 0; !fs.existsSync(portFile) && i < 100; i++) await sleep(200);
    const port = fs.readFileSync(portFile, "utf8").split("\n")[0];
    const tab = (await (await fetch(`http://127.0.0.1:${port}/json/list`)).json()).find((t) => t.type === "page");
    socket = new WebSocket(tab.webSocketDebuggerUrl);
    await new Promise((ok, fail) => ((socket.onopen = ok), (socket.onerror = fail)));
    const waiting = new Map();
    let id = 0;
    socket.onmessage = (m) => {
      const data = JSON.parse(m.data);
      waiting.get(data.id)?.(data);
    };
    const send = (method, params) =>
      new Promise((ok, fail) => {
        waiting.set(++id, (d) => (d.error ? fail(new Error(d.error.message)) : ok(d.result)));
        socket.send(JSON.stringify({ id, method, params }));
      });
    const run = async (expression) => (await send("Runtime.evaluate", { expression, returnByValue: true })).result.value;

    await send("Page.navigate", { url: `http://127.0.0.1:${server.address().port}/` });
    await sleep(1500);
    const drop = async (elementId) => {
      const [x, y] = await run(`(() => { const r = document.getElementById("${elementId}").getBoundingClientRect(); return [r.x + 10, r.y + 10]; })()`);
      for (const type of ["dragEnter", "dragOver", "drop"])
        await send("Input.dispatchDragEvent", { type, x, y, data: { items: [], files: [aio], dragOperationsMask: 1 } });
      await sleep(700);
    };
    for (const element of ["a", "b", "c", "zone", "d", "e"]) await drop(element);
    const got = await run("window.got");
    assert.deepStrictEqual(got, { leak: false, a: ["Me.jpg"], b: ["My CV.pdf"], c: ["Work.pdf"], zone: ["Me.jpg"] }, JSON.stringify(got));
    assert.strictEqual(await run("location.pathname"), "/", "the browser must not open the dropped file");

    // "Upload File" button: the .aio is picked in the Windows window instead of dropped.
    const box = 'document.getElementById("sTest-uploadFile-candidateResume")';
    // read in the same tick: headless closes the window at once, which puts accept back
    assert.match(await run(`(${box}.click(), ${box}.accept)`), /\.aio$/, "the open window must be able to list .aio");
    const { result } = await send("Runtime.evaluate", { expression: box });
    await send("DOM.setFileInputFiles", { files: [aio], objectId: result.objectId });
    await sleep(700);
    assert.deepStrictEqual(await run(`window.got["sTest-uploadFile-candidateResume"]`), ["My CV.pdf"]);
    assert.strictEqual(await run("window.got.leak"), false, "the page saw the .aio");
    assert.strictEqual(await run(`${box}.accept`), ".docx, .rtf, .doc, .pdf", "accept must be put back");

    // An input inside a shadow root, and one the page never adds: neither may see the .aio.
    const pickInto = async (setup, expression) => {
      await run(setup);
      const { result } = await send("Runtime.evaluate", { expression });
      await send("DOM.setFileInputFiles", { files: [aio], objectId: result.objectId });
      await sleep(700);
    };
    const listen = (name) => `for (const t of ["input", "change"]) i.addEventListener(t, () => { const n = [...i.files].map((f) => f.name); got.${name} = n; got.leak ||= n.some((x) => x.endsWith(".aio")); });`;
    await pickInto(
      `(() => { const h = document.body.appendChild(document.createElement("div")); h.attachShadow({ mode: "open" }).innerHTML = '<label>Resume <input type="file" name="resume"></label>'; window.i = h.shadowRoot.querySelector("input"); ${listen("shadow")} })()`,
      "window.i"
    );
    await pickInto(`(() => { const i = document.createElement("input"); i.type = "file"; i.name = "resume"; window.j = i; ${listen("detached")} i.click(); })()`, "window.j");
    const more = await run("window.got");
    assert.deepStrictEqual([more.shadow, more.detached, more.leak], [["My CV.pdf"], ["My CV.pdf"], false], JSON.stringify(more));
    await send("Browser.close").catch(() => {});
  } finally {
    socket?.close();
    child.kill();
    server.close();
  }
}

main()
  .catch((e) => {
    console.error(e);
    process.exitCode = 1;
  })
  .finally(async () => {
    await sleep(1500); // Brave lets go of its profile
    fs.rmSync(work, { recursive: true, force: true, maxRetries: 5, retryDelay: 500 });
  });
