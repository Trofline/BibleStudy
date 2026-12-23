// Runs before the first paint so a chosen light or dark look does not flash.
try {
  var s = JSON.parse(localStorage.getItem("bsweb:settings") || "{}");
  if (s.theme === "light" || s.theme === "dark") document.documentElement.dataset.theme = s.theme;
} catch (e) { /* no storage: the look of the system */ }
