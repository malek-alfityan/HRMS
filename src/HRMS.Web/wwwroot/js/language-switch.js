// The language button. When the user typed in a form, or the page shows the errors of one, a copy of the form is sent, marked
// so that the server only writes the page again in the other language and saves nothing (see FormLanguage).
(function () {
  let edited = null;
  const isPageForm = form => form && form.method === 'post' && !form.classList.contains('language-switch');
  ['input', 'change'].forEach(name => document.addEventListener(name, event => {
    if (isPageForm(event.target.form)) {
      edited = event.target.form;
    }
  }));

  // The form that this page is the answer to. One form can have two buttons, such as Approve and Reject.
  function sentForm() {
    const isHere = address => address !== null && new URL(address, location.href).pathname === location.pathname;
    return [...document.forms].find(form => isPageForm(form)
      && [form, ...form.querySelectorAll('[formaction]')].some(item => isHere(item.getAttribute('action') ?? item.getAttribute('formaction'))));
  }

  function copyOf(form, address) {
    const copy = document.createElement('form');
    copy.method = 'post';
    copy.action = address;
    copy.hidden = true;
    copy.add = (name, value) => {
      const field = document.createElement('input');
      field.type = 'hidden';
      field.name = name;
      field.value = value;
      copy.append(field);
    };

    const passwords = [...form.querySelectorAll('input[type="password"]')].map(field => field.name);
    new FormData(form).forEach((value, name) => {
      if (value instanceof File) {
        if (value.name) {
          copy.add('form-file', name); // The user has to choose it again.
        }
      } else if (!passwords.includes(name)) {
        copy.add(name, value);
      }
    });
    passwords.forEach(name => copy.add('form-password', name));
    return copy;
  }

  document.querySelectorAll('.language-switch').forEach(function (button) {
    button.addEventListener('submit', function (event) {
      button.classList.add('changing'); // Moves the knob at the click, before the page opens in the other language.

      const state = button.dataset.form; // "sent", "draft" or nothing.
      const sent = state && sentForm();
      const form = sent || edited;
      if (!form) {
        return; // Nothing to keep: the page opens again.
      }

      event.preventDefault();
      const copy = copyOf(form, sent ? location.href : form.action);
      copy.add('form-language', button.elements.language.value);
      if (state !== 'sent') {
        copy.add('form-draft', 'true');
      }
      button.querySelectorAll('[name="form-error"]').forEach(error => copy.add(error.name, error.value));
      document.body.append(copy);
      copy.submit();
      copy.remove();
    });
    window.addEventListener('pageshow', () => button.classList.remove('changing')); // After Back.
  });
})();
