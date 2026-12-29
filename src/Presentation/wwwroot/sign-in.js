const form = document.querySelector('form'), alert = form.querySelector('[role=alert]'), button = form.querySelector('button');
form.addEventListener('submit', async e => {
  e.preventDefault();
  alert.textContent = '';
  button.disabled = true;
  try {
    const answer = await fetch('/sign-in', { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(Object.fromEntries(new FormData(form))) });
    if (answer.ok) return location.assign('/catalog');
    alert.textContent = (await answer.json().catch(() => ({}))).problem ?? "Sign-in isn't working right now. Try again in a minute.";
  } catch { alert.textContent = "Can't reach the server. Check your connection and try again."; }
  button.disabled = false;
});
