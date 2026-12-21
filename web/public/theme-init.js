(function () {
  try {
    var stored = localStorage.getItem("santechture.theme");
    if (stored === "dark" || (!stored && window.matchMedia("(prefers-color-scheme: dark)").matches)) {
      document.documentElement.classList.add("dark");
    }
  } catch (error) {}
})();
