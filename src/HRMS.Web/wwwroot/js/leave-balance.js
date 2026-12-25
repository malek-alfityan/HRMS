// Shows the balance of the leave type that the user chooses.
(function () {
  const type = document.getElementById('LeaveTypeId');
  const text = document.getElementById('balance-text');
  if (!type || !text) {
    return; // This user cannot request leave.
  }

  function show() {
    text.textContent = type.selectedOptions[0]?.dataset.balance ?? '';
  }

  type.addEventListener('change', show);
  window.addEventListener('pageshow', show); // After Back, the browser may keep another choice.
})();
