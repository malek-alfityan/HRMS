// Fills in the work email of the chosen employee, unless the user typed another email.
(function () {
  const employee = document.getElementById('EmployeeId');
  const email = document.getElementById('Email');
  let suggested = employee.selectedOptions[0].dataset.email || '';

  employee.addEventListener('change', () => {
    const next = employee.selectedOptions[0].dataset.email || '';
    if (email.value === '' || email.value === suggested) {
      email.value = next;
    }
    suggested = next;
  });
})();
