// Shows the balance of the chosen leave type, for the year of the first day.
(function () {
  const type = document.getElementById('LeaveTypeId');
  const firstDay = document.getElementById('StartDate');
  const text = document.getElementById('balance-text');
  if (!type || !firstDay || !text) {
    return; // This user cannot request leave.
  }

  function show() {
    const balances = JSON.parse(type.selectedOptions[0]?.dataset.balances ?? '{}');
    const year = firstDay.value ? Number(firstDay.value.slice(0, 4)) : text.dataset.year;
    text.textContent = balances[year] ?? '';
  }

  type.addEventListener('change', show);
  firstDay.addEventListener('change', show);
  window.addEventListener('pageshow', show); // After Back, the browser may keep another choice.
})();
