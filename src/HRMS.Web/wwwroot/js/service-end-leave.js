// Shows what happens to the leave when the user chooses another last working day.
(function () {
  const day = document.getElementById('LastWorkingDay');
  const section = document.getElementById('service-end-leave');
  if (!day || !section) {
    return;
  }

  let latest = 0;

  async function show() {
    const current = ++latest;
    section.hidden = true; // Never leave the numbers of another day on the page.

    if (!day.value) {
      return;
    }

    try {
      const response = await fetch(`${section.dataset.url}?lastWorkingDay=${encodeURIComponent(day.value)}`);
      const html = await response.text();

      // An older answer may arrive last, and an ended session answers with the sign-in page.
      if (current === latest && response.ok && !response.redirected) {
        section.innerHTML = html;
        section.hidden = false;
      }
    } catch {
      // Without a connection the section stays hidden. The server applies the same rules when the form is sent.
    }
  }

  day.addEventListener('change', show);
  window.addEventListener('pageshow', () => {
    if (day.value !== day.defaultValue) {
      show(); // After Back, the browser may keep another day.
    }
  });
})();
