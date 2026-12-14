// Net.Code.Pdf playground: shows the PDF bytes from .NET in the browser's PDF viewer, downloads them, keeps the
// address in step with the editors and switches the theme like the documentation site does.
window.playground = (() => {
  let url = null;

  return {
    showPdf(bytes) {
      const next = URL.createObjectURL(new Blob([bytes], { type: "application/pdf" }));
      document.getElementById("pdf").src = next + "#view=FitH";
      if (url) setTimeout(URL.revokeObjectURL, 1000, url);
      url = next;
    },
    download(name) {
      if (!url) return;
      const a = Object.assign(document.createElement("a"), { href: url, download: name });
      document.body.append(a);
      a.click();
      a.remove();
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
