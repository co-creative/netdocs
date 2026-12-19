// Net.Code.Pdf playground: shows the PDF bytes from .NET in the browser's PDF viewer (the PDF tab), saves files
// (the PDF, review.json), keeps the address in step with the editors and switches the theme like the documentation
// site does. The live preview is js/preview.js.
window.playground = (() => {
  let url = null;

  return {
    showPdf(bytes) {
      const next = URL.createObjectURL(new Blob([bytes], { type: "application/pdf" }));
      document.getElementById("pdf").src = next + "#view=FitH";
      if (url) setTimeout(URL.revokeObjectURL, 1000, url);
      url = next;
    },
    save(name, data, type) {
      const href = URL.createObjectURL(new Blob([data], { type }));
      const a = Object.assign(document.createElement("a"), { href, download: name });
      document.body.append(a);
      a.click();
      a.remove();
      setTimeout(URL.revokeObjectURL, 1000, href);
    },
    setQuery(query) {
      history.replaceState(null, "", location.pathname + query);
    },
    copy(text) {
      return navigator.clipboard.writeText(text);
    },
    toggleTheme() {
      const next = document.documentElement.dataset.theme === "light" ? "dark" : "light";
      document.documentElement.dataset.theme = next;
      localStorage.setItem("theme", next);
    },
  };
})();
