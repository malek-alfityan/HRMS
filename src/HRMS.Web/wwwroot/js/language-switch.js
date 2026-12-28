// Moves the knob at the click, before the page opens in the other language.
document.querySelectorAll('.language-switch').forEach(function (form) {
  form.addEventListener('submit', () => form.classList.add('changing'));
  window.addEventListener('pageshow', () => form.classList.remove('changing')); // After Back.
});
