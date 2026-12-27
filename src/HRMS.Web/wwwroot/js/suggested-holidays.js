// Opens the chosen year, shows the holidays of one month, and selects all the holidays that are shown.
(function () {
  const year = document.getElementById('year');
  year.addEventListener('change', () => year.form.submit());

  const form = document.getElementById('suggested-holidays');
  if (!form) {
    return; // The service has no holidays, or it is not available.
  }

  const month = document.getElementById('month');
  const all = document.getElementById('select-all');
  const rows = [...form.querySelectorAll('tr[data-month]')];
  const boxes = () => rows.filter(row => !row.hidden).flatMap(row => [...row.querySelectorAll('input[type="checkbox"]')]);

  function showSelection() {
    const shown = boxes();
    const chosen = shown.filter(box => box.checked).length;
    all.disabled = shown.length === 0;
    all.checked = chosen > 0 && chosen === shown.length;
    all.indeterminate = chosen > 0 && chosen < shown.length;
  }

  function showMonth() {
    rows.forEach(row => {
      row.hidden = month.value !== '' && row.dataset.month !== month.value;
      if (row.hidden) {
        // Only what the user sees can be added.
        row.querySelectorAll('input[type="checkbox"]').forEach(box => { box.checked = false; });
      }
    });
    document.getElementById('no-holidays').hidden = rows.some(row => !row.hidden);
    form.elements.Month.value = month.value;
    showSelection();
  }

  month.addEventListener('change', showMonth);
  all.addEventListener('change', () => {
    boxes().forEach(box => { box.checked = all.checked; });
    showSelection();
  });
  form.addEventListener('change', showSelection);
  window.addEventListener('pageshow', showMonth); // After Back, the browser may keep another month.
})();
