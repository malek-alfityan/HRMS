// When the user chooses a department, offers only its positions and managers. The server checks the choice again.
(function () {
  const department = document.getElementById('DepartmentId');
  const position = document.getElementById('PositionId');
  const manager = document.getElementById('ManagerEmployeeId');
  const leaving = document.getElementById('leaving-department'); // Only on the transfer page.

  function fill(select, options) {
    select.length = 1; // Keeps the first line, such as "Choose a position".
    options.forEach(option => select.add(new Option(option.text, option.id)));
  }

  department.addEventListener('change', async () => {
    const chosen = department.value;
    fill(position, []);
    fill(manager, []);
    if (leaving) {
      leaving.hidden = !chosen || chosen === department.dataset.current;
    }
    if (!chosen) {
      return;
    }

    const url = new URL(department.dataset.optionsUrl, location.href);
    url.searchParams.set('departmentId', chosen);
    const response = await fetch(url);
    if (response.ok && department.value === chosen) { // The user may have chosen another one meanwhile.
      const options = await response.json();
      fill(position, options.positions);
      fill(manager, options.managers);
    }
  });
})();
