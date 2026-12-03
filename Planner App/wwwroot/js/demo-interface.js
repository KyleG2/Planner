// Guard one navigation form against double submission. The protected intent handles a lost
// response; no planner changes are replayed. Native POST forms work without JavaScript.
document.querySelectorAll('form[data-demo-submit]').forEach(form => {
    let submitted = false;
    form.addEventListener('submit', event => {
        if (submitted) { event.preventDefault(); return; }
        submitted = true;
        form.setAttribute('aria-busy', 'true');
        const button = form.querySelector('button[type="submit"]');
        if (button) { button.disabled = true; button.textContent = form.dataset.busyLabel || 'Please wait...'; }
    });
});
