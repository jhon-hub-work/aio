// Pure logic: read a .aio and decide which file an upload box wants. No DOM here (tested with node).
const AIO = (() => {
  const TYPES = {
    jpg: "image/jpeg",
    png: "image/png",
    pdf: "application/pdf",
    docx: "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
    html: "text/html",
  };
  const WORDS = {
    resume: /resume|résumé|\bcv\b|curriculum/i,
    portfolio: /portfolio|work sample/i,
    photo: /photo|picture|avatar|headshot|selfie|profile image/i,
  };
  // First entry wins when the box allows several.
  const PREFER = { photo: ["jpg", "png"], resume: ["pdf", "docx"], portfolio: ["pdf", "html"] };

  async function read(blob) {
    const buf = new Uint8Array(await blob.arrayBuffer());
    const view = new DataView(buf.buffer);
    let end = buf.length - 22;
    while (end >= 0 && view.getUint32(end, true) !== 0x06054b50) end--;
    if (end < 0) throw new Error("Not an .aio file.");
    const entries = new Map();
    let at = view.getUint32(end + 16, true);
    for (let i = view.getUint16(end + 10, true); i > 0; i--) {
      const nameLength = view.getUint16(at + 28, true);
      const name = new TextDecoder().decode(buf.subarray(at + 46, at + 46 + nameLength));
      const local = view.getUint32(at + 42, true);
      const start = local + 30 + view.getUint16(local + 26, true) + view.getUint16(local + 28, true);
      entries.set(name, { method: view.getUint16(at + 10, true), data: buf.subarray(start, start + view.getUint32(at + 20, true)) });
      at += 46 + nameLength + view.getUint16(at + 30, true) + view.getUint16(at + 32, true);
    }
    const bytes = async (name) => {
      const entry = entries.get(name);
      if (!entry) return null;
      if (entry.method === 0) return new Blob([entry.data]);
      return new Response(new Blob([entry.data]).stream().pipeThrough(new DecompressionStream("deflate-raw"))).blob();
    };
    const manifestBlob = await bytes("manifest.json");
    if (!manifestBlob) throw new Error("Not an .aio file (no manifest).");
    const manifest = JSON.parse(await manifestBlob.text());
    if (manifest.version !== 1) throw new Error("This .aio was made by a different version.");
    const files = [];
    for (const slot of Object.keys(PREFER)) {
      for (const path of manifest.slots?.[slot] ?? []) {
        const name = path.split(/[\\/]/).pop();
        const ext = name.split(".").pop().toLowerCase();
        const data = TYPES[ext] && (await bytes(path));
        if (data) files.push({ slot, ext, file: new File([data], name, { type: TYPES[ext] }) });
      }
    }
    return files;
  }

  function accepts(accept, ext) {
    const list = (accept || "").toLowerCase().replaceAll("image/jpg", "image/jpeg").split(",").map((s) => s.trim()).filter(Boolean);
    if (!list.length || list.includes("*/*")) return true;
    const names = ext === "jpg" ? [".jpg", ".jpeg"] : ext === "html" ? [".html", ".htm"] : ["." + ext];
    return list.some((a) => names.includes(a) || a === TYPES[ext] || (a.endsWith("/*") && TYPES[ext].startsWith(a.slice(0, -1))));
  }

  const slotsIn = (text) => Object.keys(WORDS).filter((slot) => WORDS[slot].test(text || ""));
  // Documents a .aio does not hold: never attach something else in their place without asking.
  const isOther = (text) => /cover[\s_-]*letter|transcript|certificat|diploma/i.test(text || "");

  // files: from read(). Returns { pick } when sure, otherwise { choose: [...] } (empty = nothing fits).
  function match(files, accept, text) {
    const allowed = files.filter((f) => accepts(accept, f.ext));
    const named = slotsIn(text);
    const pool = named.length === 1 ? allowed.filter((f) => f.slot === named[0]) : allowed;
    // Attach by itself only when the box says what it wants; otherwise ask.
    if (named.length !== 1 || isOther(text) || !pool.length) return { choose: pool };
    const order = PREFER[named[0]];
    return { pick: pool.sort((a, b) => order.indexOf(a.ext) - order.indexOf(b.ext))[0] };
  }

  return { read, match, slotsIn, isOther };
})();

if (typeof module !== "undefined") module.exports = AIO;
