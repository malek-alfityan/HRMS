// Checks a field with an error again while the user corrects it. By default the message disappears only
// when the user leaves the field: the Save button then moves up under the mouse and the click is lost.
$(document).on('input', '.input-validation-error', function () {
  $(this).valid();
});
