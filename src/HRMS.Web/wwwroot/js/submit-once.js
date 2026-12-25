// Turns the buttons off after the first click, so a double click does not send the form twice.
document.querySelectorAll('form[data-submit-once]').forEach(function (form) {
  form.addEventListener('submit', function () {
    form.querySelectorAll('button[type="submit"]').forEach(function (button) {
      button.disabled = true;
    });
  });
});

// The browser may show the old page again after Back: the button must work there.
window.addEventListener('pageshow', function () {
  document.querySelectorAll('form[data-submit-once] button[type="submit"]').forEach(function (button) {
    button.disabled = false;
  });
});
