// Pure logic: read a .aio and decide which file an upload box wants. No DOM here (tested with node).
const AIO = (() => {
  const TYPES = {
    jpg: "image/jpeg",
    png: "image/png",
    gif: "image/gif",
    bmp: "image/bmp",
    webp: "image/webp",
    pdf: "application/pdf",
    doc: "application/msword",
    docx: "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
    rtf: "application/rtf",
    txt: "text/plain",
    csv: "text/csv",
    xlsx: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
    pptx: "application/vnd.openxmlformats-officedocument.presentationml.presentation",
    html: "text/html",
    mp4: "video/mp4",
    mp3: "audio/mpeg",
    zip: "application/zip",
  };
  // Other words a site may use for the usual names. Any other item matches its own name.
  const SYNONYMS = {
    photo: ["picture", "avatar", "headshot", "selfie", "profile image"],
    resume: ["résumé", "cv", "curriculum"],
    portfolio: ["work sample"],
  };
  // Words every upload box says. An item with such a name never wins by itself.
  const GENERIC = ["file", "files", "document", "documents", "upload", "attachment", "image"];
  // Documents people often have not added: never attach something else in their place without asking.
  const OTHER = /cover[\s_-]*letter|transcript|certificat|diploma/i;
  // First entry wins when the box allows several formats of one item.
  const PREFER = ["pdf", "jpg", "png", "docx", "html"];

  async function read(blob) {
    const buf = new Uint8Array(await blob.arrayBuffer());
    const view = new DataView(buf.buffer);
    let end = buf.length - 22;
    while (end >= 0 && view.getUint32(end, true) !== 0x06054b50) end--;
    if (end < 0) throw new Error("This is not an AIO file.");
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
    if (!manifestBlob) throw new Error("This is not an AIO file.");
    const manifest = JSON.parse(await manifestBlob.text());
    const items =
      manifest.version === 1 // the first version had three fixed places
        ? ["Photo", "Resume", "Portfolio"].map((name) => ({ name, files: manifest.slots?.[name.toLowerCase()] }))
        : manifest.version === 2
          ? manifest.items
          : null;
    if (!items) throw new Error("A newer version of AIO made this file.");
    const files = [];
    for (const item of items) {
      for (const path of item.files ?? []) {
        const name = path.split(/[\\/]/).pop();
        const ext = name.split(".").pop().toLowerCase();
        const data = await bytes(path);
        if (data) files.push({ item: String(item.name), ext, file: new File([data], name, { type: TYPES[ext] || "application/octet-stream" }) });
      }
    }
    return files;
  }

  function accepts(accept, ext) {
    const list = (accept || "").toLowerCase().replaceAll("image/jpg", "image/jpeg").split(",").map((s) => s.trim()).filter(Boolean);
    if (!list.length || list.includes("*/*")) return true;
    const names = ext === "jpg" ? [".jpg", ".jpeg"] : ext === "html" ? [".html", ".htm"] : ["." + ext];
    const type = TYPES[ext] || "";
    return list.some((a) => names.includes(a) || a === type || (a.endsWith("/*") && type.startsWith(a.slice(0, -1))));
  }

  // "candidateResume", "upload_cv" -> words
  const plain = (text) => String(text || "").replace(/([a-z])([A-Z])/g, "$1 $2").replace(/[_-]+/g, " ").toLowerCase();

  // The item names a box's text speaks of. "Activity report" beats "Report".
  function named(files, text) {
    const words = plain(text);
    const hits = [];
    for (const item of new Set(files.map((f) => f.item))) {
      const own = plain(item);
      if (GENERIC.includes(own.replace(/ \d+$/, ""))) continue;
      for (const word of [own, ...(Object.hasOwn(SYNONYMS, own) ? SYNONYMS[own] : [])]) {
        const safe = word.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
        if (new RegExp(`(?<![\\p{L}\\p{N}])${safe}s?(?![\\p{L}\\p{N}])`, "u").test(words)) hits.push({ item, word });
      }
    }
    const best = hits.filter((h) => !hits.some((o) => o.item !== h.item && o.word !== h.word && o.word.includes(h.word)));
    return [...new Set(best.map((h) => h.item))];
  }

  const isOther = (text) => OTHER.test(text || "");

  // files: from read(). Returns { pick } when sure, otherwise { choose: [...] } (empty = nothing fits).
  function match(files, accept, text) {
    const allowed = files.filter((f) => accepts(accept, f.ext));
    const names = named(files, text);
    const pool = names.length === 1 ? allowed.filter((f) => f.item === names[0]) : allowed;
    // Attach by itself only when the box says which item it wants; otherwise ask.
    if (names.length !== 1 || !pool.length || (isOther(text) && !isOther(names[0]))) return { choose: pool.length ? pool : allowed };
    const rank = (f) => (PREFER.indexOf(f.ext) + 1 || PREFER.length + 1);
    return { pick: pool.sort((a, b) => rank(a) - rank(b))[0] };
  }

  return { read, match, named, isOther };
})();

if (typeof module !== "undefined") module.exports = AIO;
