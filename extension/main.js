// Runs in the page's own world. Some sites create a file input and never add it to the page;
// its events would skip content.js and the site would get the whole .aio. Park it on <html>
// while the open window is up.
(() => {
  for (const method of ["click", "showPicker"]) {
    const original = HTMLInputElement.prototype[method];
    if (!original) continue;
    HTMLInputElement.prototype[method] = function (...args) {
      if (this.type === "file" && !this.isConnected) {
        this.style.display = "none";
        document.documentElement.append(this);
        const park = () => this.remove();
        // bubble phase on window: content.js has already stopped a .aio by then
        this.addEventListener("cancel", park, { once: true });
        this.addEventListener("change", park, { once: true });
      }
      return original.apply(this, args);
    };
  }
})();
