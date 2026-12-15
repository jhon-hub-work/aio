// Catches a dropped .aio before the page sees it and hands the page only the matching file.
(() => {
  const INPUT = 'input[type="file"]';
  const nearest = (el, find) => {
    for (let i = 0; el && i < 5; i++, el = el.parentElement || el.getRootNode().host) {
      const found = find(el);
      if (found !== undefined) return found;
    }
  };

  // The box the drop belongs to: the input itself, a label's input, or the only input nearby.
  const inputFor = (target) =>
    nearest(target, (el) => {
      if (el.matches(INPUT)) return el;
      if (el.control?.matches(INPUT)) return el.control;
      const inside = el.querySelectorAll(INPUT);
      if (inside.length) return inside.length === 1 ? inside[0] : null;
    }) || null;

  // Words that describe the box. Stops at the first level that names a slot.
  const textFor = (input, target) => {
    const own = input
      ? [...(input.labels || [])].map((l) => l.innerText).concat(input.name, input.id, input.getAttribute("aria-label")).join(" ")
      : "";
    const words = own.replace(/[_-]/g, " ");
    if (AIO.slotsIn(words).length || AIO.isOther(words)) return words;
    // an input main.js parked on <html> has no surroundings of its own
    if (input?.parentElement === document.documentElement) return words;
    return (
      nearest(input || target, (el) => {
        if (el.querySelectorAll(INPUT).length > 1) return ""; // text would mix two boxes
        const text = (el.innerText || "").slice(0, 300);
        if (AIO.slotsIn(text).length) return text;
      }) || ""
    );
  };

  const attach = (file, input, target) => {
    const transfer = new DataTransfer();
    transfer.items.add(file);
    if (input) {
      input.files = transfer.files;
      input.dispatchEvent(new Event("input", { bubbles: true }));
      input.dispatchEvent(new Event("change", { bubbles: true }));
      return true;
    }
    // shortcut: custom drop zones may ignore a re-sent drop; use the Windows app there.
    const send = (type) => target.dispatchEvent(new DragEvent(type, { bubbles: true, cancelable: true, composed: true, dataTransfer: transfer }));
    send("dragenter");
    send("dragover");
    // Only a cancelled drop means a zone took it; many pages cancel dragover everywhere.
    return !send("drop");
  };

  // Closed shadow root so the page cannot click a choice for the user.
  let host;
  const note = (message, choices = [], onPick) => {
    host?.remove();
    host = document.createElement("div");
    const root = host.attachShadow({ mode: "closed" });
    const box = document.createElement("div");
    box.setAttribute("role", "status");
    box.style.cssText = "position:fixed;right:16px;bottom:16px;z-index:2147483647;max-width:320px;padding:12px 14px;background:#111;color:#fff;font:14px/1.4 system-ui;border-radius:8px";
    box.textContent = message;
    const button = (label, action) => {
      const b = document.createElement("button");
      b.textContent = label;
      b.style.cssText = "display:block;margin-top:8px;padding:6px 10px;font:inherit;cursor:pointer";
      b.addEventListener("click", (e) => e.isTrusted && action());
      box.append(b);
    };
    for (const c of choices) button(`${c.slot}: ${c.file.name}`, () => onPick(c));
    button("Close", () => host.remove());
    root.append(box);
    document.documentElement.append(host);
    if (!choices.length) {
      const mine = host;
      setTimeout(() => mine.remove(), 6000);
    }
  };

  // Without this the browser opens the file instead of firing a drop next to a file input.
  addEventListener("dragover", (e) => {
    const target = e.composedPath()[0];
    if (e.isTrusted && e.dataTransfer?.types.includes("Files") && target instanceof Element && inputFor(target)) e.preventDefault();
  }, true);

  const aioIn = (files) => [...(files || [])].find((f) => /\.aio$/i.test(f.name));

  // input: the box to fill (null for a custom drop zone); target: where to re-send a drop.
  const handle = async (aio, input, target) => {
    const use = (choice) => {
      const taken = attach(choice.file, input, target);
      note(
        !taken
          ? "This spot did not take the file. Drop on the upload box, or use the AIO app."
          : input
            ? `Attached ${choice.file.name}. Check it, then submit yourself.`
            : `Sent ${choice.file.name} to that spot. Check the page shows it before you submit.`
      );
    };
    try {
      const accept = input?.accept || "";
      const { pick, choose } = AIO.match(await AIO.read(aio), accept, textFor(input, target));
      if (pick) use(pick);
      else if (choose.length) note("Which one does this box want?", choose, use);
      else note(`Nothing in your .aio fits this box${accept ? ` (it wants ${accept})` : ""}.`);
    } catch (error) {
      note(error.message);
    }
  };

  // The page must never receive the .aio: it holds every file.
  addEventListener("drop", (e) => {
    const aio = e.isTrusted && aioIn(e.dataTransfer?.files);
    if (!aio) return;
    e.preventDefault();
    e.stopImmediatePropagation();
    const target = e.composedPath()[0];
    handle(aio, inputFor(target), target);
  }, true);

  // Inputs whose accept list we widened, with the original to put back.
  const widened = new WeakMap();
  const restore = (input) => {
    if (!widened.has(input)) return;
    input.accept = widened.get(input);
    widened.delete(input);
  };

  // Picked in the Windows open window (an "Upload" button) instead of dropped.
  for (const type of ["input", "change", "cancel"])
    addEventListener(type, (e) => {
      const input = e.composedPath()[0];
      if (!(input instanceof Element) || !input.matches(INPUT)) return;
      if (type !== "input") restore(input);
      const aio = e.isTrusted && type !== "cancel" && aioIn(input.files);
      if (!aio) return;
      e.stopImmediatePropagation();
      // inside a shadow root "change" never reaches window, so act on "input" there
      if (type !== (input.getRootNode() === document ? "change" : "input")) return;
      restore(input);
      input.value = ""; // the page must not keep the .aio
      handle(aio, input, input);
    }, true);

  // Let the open window list .aio files on boxes that only allow other types.
  addEventListener("click", (e) => {
    const input = e.composedPath()[0];
    if (!(input instanceof Element) || !input.matches(INPUT) || !input.accept || input.accept.includes(".aio")) return;
    widened.set(input, input.accept);
    input.accept = `${input.accept},.aio`;
  }, true);
})();
