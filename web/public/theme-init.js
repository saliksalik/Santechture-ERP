(function () {
  try {
    var stored = localStorage.getItem("santechture.theme");
    if (stored === "dark" || (!stored && window.matchMedia("(prefers-color-scheme: dark)").matches)) {
      document.documentElement.classList.add("dark");
    }
  } catch (error) {}
  try {
    var palette = localStorage.getItem("serp.palette");
    if (palette && /^[a-z]{3,12}$/.test(palette)) {
      document.documentElement.setAttribute("data-theme", palette);
    }
  } catch (error) {}
})();
