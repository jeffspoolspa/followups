// Shows the catalogs and sends what one press of Save changed. The rules are in src/Domain: a refused save comes back with why.
const $ = s => document.querySelector(s);
const esc = s => String(s).replace(/[&<>"']/g, c => `&#${c.charCodeAt()};`);
const money = n => n.toLocaleString('en-US', { style: 'currency', currency: 'USD' });
const icon = d => `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="${d}"/></svg>`;
const up = 'M12 19V5M6 11l6-6 6 6', down = 'M12 5v14M6 13l6 6 6-6', x = 'M6 6l12 12M18 6L6 18';
const tabs = { issues: ['Issues', 'New subtype'], actions: ['Actions', 'New action'], templates: ['Estimate templates', 'New template'] };

let book;                                          // what the server last sent
let tab, chosen = {}, draft, dirty, isNew, saving; // draft: the row being edited, with items when it is a subtype

const by = (rows, id) => rows.find(r => r.id === id);
const isSubtype = () => !!draft?.items;
const typeName = s => by(book.types, s.typeId).name;
const issuesOf = s => book.issues.filter(i => i.subtypeId === s.id);
const total = t => t.lines.reduce((sum, l) => sum + l.quantity * l.price, 0);
const line = () => ({ item: '', quantity: 1, price: 0, taxed: true });
const option = (value, text, on) => `<option value="${esc(value)}" ${on ? 'selected' : ''}>${esc(text)}</option>`;
const yesNo = (id, label, on, no = 'No') => `<label><span>${label}</span><select class="f" id="${id}">${option('1', 'Yes', on)}${option('', no, !on)}</select></label>`;

function load() {
  const rows = tab === 'issues' ? [...book.issues, ...book.subtypes] : book[tab];
  const row = by(rows, chosen[tab]) ?? rows[0];
  draft = row && structuredClone(row);
  if (row && 'typeId' in row) Object.assign(draft, { type: typeName(row), items: issuesOf(row).map(({ id, name }) => ({ id, name })) });
  chosen[tab] = row?.id;
  dirty = isNew = false;
}

function start() {
  draft = { id: crypto.randomUUID(), name: '', ...{ issues: { type: '', items: [{ name: '' }] }, actions: { needsEstimate: true, templateId: null }, templates: { lines: [line()] } }[tab] };
  dirty = false;
  isNew = true;
}

function list() {
  const q = $('#find').value.trim().toLowerCase(), hit = s => s.toLowerCase().includes(q);
  const row = (r, side, { bad, group } = {}) => `<button class="row ${group ? 'group' : ''}" data-id="${r.id}" aria-pressed="${r.id === chosen[tab] && !isNew}"><b>${esc(r.name)}</b><span class="${bad ? 'bad' : ''}">${esc(side)}</span></button>`;
  const issue = i => row(i, !i.needsAction ? 'No action needed' : i.actionIds[0] ? by(book.actions, i.actionIds[0]).name : 'Needs an action', { bad: i.needsAction && !i.actionIds[0] });
  const rows = tab === 'issues'
    ? book.subtypes.map(s => [s, issuesOf(s).filter(i => hit(`${s.name} ${i.name}`))]).filter(([s, m]) => m.length || hit(s.name))
        .map(([s, m]) => row(s, 'Edit', { group: true }) + m.map(issue).join(''))
    : book[tab].filter(r => hit(r.name)).map(r => row(r, tab === 'actions' ? by(book.templates, r.templateId)?.name ?? '' : money(total(r))));
  $('#list').innerHTML = (tab === 'issues' ? '' : '<div class="gap"></div>') + (rows.join('') || `<p class="none">${q ? 'Nothing matches.' : 'Nothing here yet.'}</p>`);
}

const subtypeFields = () => `
  <label><span>Type</span><input class="f" id="type" list="types" value="${esc(draft.type)}"><datalist id="types">${book.types.map(t => `<option>${esc(t.name)}</option>`).join('')}</datalist></label>
  <div><h3>Issues</h3><ul class="acts">${draft.items.map((i, n) => `<li class="${i.id ? '' : 'typing'}">${i.id ? `<div>${esc(i.name)}</div>` : `<input class="f" data-item="${n}" aria-label="New issue" placeholder="New issue" value="${esc(i.name)}">`}<button class="icon" data-out="${n}" aria-label="Remove ${esc(i.name || 'new issue')}">${icon(x)}</button></li>`).join('')}</ul>
  <button class="pill gray more" id="additem">Add issue</button></div>`;

function issueFields() {
  const ids = draft.actionIds, left = book.actions.filter(a => !ids.includes(a.id));
  const action = (id, n) => `<li><div>${esc(by(book.actions, id).name)}</div><button class="icon" data-up="${n}" aria-label="Move up" ${n ? '' : 'disabled'}>${icon(up)}</button><button class="icon" data-down="${n}" aria-label="Move down" ${n < ids.length - 1 ? '' : 'disabled'}>${icon(down)}</button><button class="icon" data-drop="${n}" aria-label="Remove">${icon(x)}</button></li>`;
  return yesNo('needsAction', 'Needs an action', draft.needsAction, 'No, keep it on record') + (!draft.needsAction ? '' : `
  <div><h3>Proposed action</h3><ul class="acts">${ids.slice(0, 1).map(action).join('')}</ul>
  ${ids.length > 1 ? `<h3 class="next">Customer can swap to</h3><ul class="acts">${ids.slice(1).map((id, n) => action(id, n + 1)).join('')}</ul>` : ''}
  <select class="f more" id="addaction" aria-label="Add an action">${option('', ids.length ? 'Add an option' : 'Choose an action', true)}${left.map(a => option(a.id, a.name)).join('')}</select></div>`);
}

function actionFields() {
  const fixes = book.issues.filter(i => i.actionIds.includes(draft.id));
  return yesNo('needsEstimate', 'Needs an estimate', draft.needsEstimate) + (!draft.needsEstimate ? '' : `
  <div><label><span>Default template (optional)</span><select class="f" id="templateId">${option('', 'None', !draft.templateId)}${book.templates.map(t => option(t.id, t.name, t.id === draft.templateId)).join('')}</select></label>
  ${draft.templateId ? `<div class="links under"><button data-go="templates" data-to="${draft.templateId}">Edit template</button></div>` : ''}</div>`)
  + (fixes.length ? `<div><h3>Issues it fixes</h3><div class="links">${fixes.map(i => `<button data-go="issues" data-to="${i.id}">${esc(by(book.subtypes, i.subtypeId).name)}: ${esc(i.name)}</button>`).join('')}</div></div>` : '');
}

const usedBy = () => tab === 'templates' ? book.actions.filter(a => a.templateId === draft.id) : [];
const templateFields = () => `
  <table><thead><tr><th>Part or service</th><th class="q">Qty</th><th class="p">Price</th><th class="t">Taxed</th><th></th></tr></thead>
  <tbody>${draft.lines.map((l, n) => `<tr><td><input class="f" aria-label="Part or service" data-line="${n}" data-k="item" value="${esc(l.item)}"></td>
  <td class="q"><input class="f" aria-label="Quantity" inputmode="numeric" data-line="${n}" data-k="quantity" value="${l.quantity}"></td>
  <td class="p"><input class="f" aria-label="Price" inputmode="decimal" data-line="${n}" data-k="price" value="${l.price.toFixed(2)}"></td>
  <td class="t"><input type="checkbox" aria-label="Taxed" data-line="${n}" data-k="taxed" ${l.taxed ? 'checked' : ''}></td>
  <td><button class="icon" data-cut="${n}" aria-label="Remove ${esc(l.item || 'line')}">${icon(x)}</button></td></tr>`).join('')}</tbody>
  <tfoot><tr><td colspan="2"><button class="pill gray" id="addline">Add line</button></td><td class="p sum" id="sum">${money(total(draft))}</td><td colspan="2"></td></tr></tfoot></table>`
  + (usedBy().length ? `<div><h3>Actions that start from it</h3><div class="links">${usedBy().map(a => `<button data-go="actions" data-to="${a.id}">${esc(a.name)}</button>`).join('')}</div></div>` : '');

function edit() {
  $('#edit').hidden = !draft;
  if (!draft) return;
  const word = isSubtype() ? 'subtype' : tab.slice(0, -1);
  const canRetire = !isNew && word !== 'issue' && !usedBy().length;
  $('#edit').innerHTML = `<button class="back">Back</button><input class="name" id="name" aria-label="Name" placeholder="Name" value="${esc(draft.name)}">`
    + (isSubtype() ? subtypeFields() : { issues: issueFields, actions: actionFields, templates: templateFields }[tab]())
    + `<div class="foot"><button class="pill dark" id="save">Save ${word}</button><span id="said" role="status"></span>${canRetire ? '<button class="pill quiet" id="retire">Retire</button>' : ''}</div>`;
  ready();
}

const ready = () => { $('#save').disabled = saving || !(dirty || isNew); };
const say = (text, bad) => { $('#said').textContent = text; $('#said').className = bad ? 'bad' : ''; };
function touch(redraw) {
  dirty = true;
  if (redraw) edit(); else ready();
  say('');
  if ($('#sum')) $('#sum').textContent = money(total(draft));
}

/** The changed rows, in an order the rules allow: a type before its subtype, and matches gone before an issue stops needing one. */
function changes(retired) {
  const { id, name } = draft;
  if (isSubtype()) {
    const known = book.types.find(t => t.name.toLowerCase() === draft.type.trim().toLowerCase());
    const typeId = known?.id ?? crypto.randomUUID();
    const kept = new Set(draft.items.map(i => i.id));
    const gone = book.issues.filter(i => i.subtypeId === id && !kept.has(i.id));
    const added = draft.items.filter(i => !i.id && i.name.trim());
    return [
      ...(known || retired ? [] : [{ kind: 'type', id: typeId, name: draft.type }]),
      { kind: 'subtype', id, typeId, name, retired },
      ...(retired ? [] : gone.map(i => ({ kind: 'issue', ...i, retired: true }))),
      ...(retired ? [] : added.map(i => ({ kind: 'issue', id: crypto.randomUUID(), subtypeId: id, name: i.name, needsAction: true }))),
    ];
  }
  if (tab === 'issues') {
    const issue = { kind: 'issue', id, subtypeId: draft.subtypeId, name, needsAction: draft.needsAction };
    const matches = { kind: 'matches', issueId: id, actionIds: draft.actionIds };
    return draft.needsAction ? [issue, matches] : [matches, issue];
  }
  if (tab === 'actions') return [{ kind: 'action', id, name, needsEstimate: draft.needsEstimate, templateId: draft.templateId, retired }];
  return [{ kind: 'template', id, name, lines: draft.lines, retired }];
}

/** The server's answer, or null once it has said why not. */
async function call(options) {
  try {
    const answer = await fetch('/api/catalog', options);
    if (answer.status === 401) return location.assign('/sign-in'), null;
    const body = await answer.json().catch(() => null);
    if (answer.ok) return body;
    return { problem: body?.problem ?? 'That didn\u2019t save. Try again in a minute.' };
  } catch { return { problem: 'Can\u2019t reach the server. Check your connection and try again.' }; }
}

async function save(retired) {
  // Retiring sends the row as it was saved, not what was typed since
  if (retired) { load(); edit(); }
  saving = true;
  ready();
  const id = draft.id;
  const answer = await call({ method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ version: book.version, edits: changes(retired) }) });
  saving = false;
  if (!answer) return;
  if (answer.problem) { ready(); return say(answer.problem, true); }
  book = answer;
  chosen[tab] = retired ? undefined : id;
  if (retired) $('main').classList.remove('open');
  load();
  list();
  edit();
  if (draft) say(retired ? 'Retired' : 'Saved');
}

const leave = () => !dirty || confirm('Leave without saving your changes?');
function show() {
  tab = location.hash.slice(1) in tabs ? location.hash.slice(1) : 'issues';
  $('nav').innerHTML = Object.entries(tabs).map(([k, [name]]) => `<a href="#${k}" ${k === tab ? 'aria-current="page"' : ''}>${name}</a>`).join('');
  $('#new').textContent = tabs[tab][1];
  $('#new').disabled = $('#find').disabled = false;
  $('#find').value = '';
  $('main').classList.remove('open');
  load();
  list();
  edit();
}

addEventListener('hashchange', show);
addEventListener('beforeunload', e => { if (dirty) e.preventDefault(); });
$('nav').addEventListener('click', e => { if (e.target.closest('a') && !leave()) e.preventDefault(); });
$('#find').addEventListener('input', list);
$('#new').addEventListener('click', () => { if (!leave()) return; start(); $('main').classList.add('open'); list(); edit(); $('#name').focus(); });
$('#out').addEventListener('click', async () => { if (!leave()) return; dirty = false; await fetch('/sign-out', { method: 'POST' }); location.assign('/sign-in'); });
$('#list').addEventListener('click', e => {
  const row = e.target.closest('.row');
  if (!row || !leave()) return;
  chosen[tab] = row.dataset.id;
  load();
  $('main').classList.add('open');
  list();
  edit();
});

$('#edit').addEventListener('input', ({ target: t }) => {
  if (saving) return;
  if (t.id === 'name' || t.id === 'type') draft[t.id] = t.value;
  else if (t.dataset.item) draft.items[t.dataset.item].name = t.value;
  else if (t.dataset.line) draft.lines[t.dataset.line][t.dataset.k] = { item: t.value, taxed: t.checked, quantity: Math.trunc(+t.value) || 0, price: +t.value || 0 }[t.dataset.k];
  else if (t.id === 'needsAction') { draft.needsAction = !!t.value; if (!t.value) draft.actionIds = []; return touch(true); }
  else if (t.id === 'needsEstimate') { draft.needsEstimate = !!t.value; if (!t.value) draft.templateId = null; return touch(true); }
  else if (t.id === 'templateId') { draft.templateId = t.value || null; return touch(true); }
  else if (t.id === 'addaction') { if (t.value) draft.actionIds.push(t.value); return touch(true); }
  touch();
});

$('#edit').addEventListener('click', e => {
  const b = e.target.closest('button');
  if (!b || saving) return;
  const d = b.dataset, ids = draft.actionIds;
  const swap = (i, j) => { [ids[i], ids[j]] = [ids[j], ids[i]]; touch(true); };
  if (b.className === 'back') $('main').classList.remove('open');
  else if (d.up) swap(+d.up, d.up - 1);
  else if (d.down) swap(+d.down, +d.down + 1);
  else if (d.drop) { ids.splice(d.drop, 1); touch(true); }
  else if (d.out) { draft.items.splice(d.out, 1); touch(true); }
  else if (d.cut) { draft.lines.splice(d.cut, 1); touch(true); }
  else if (b.id === 'additem') { draft.items.push({ name: '' }); touch(true); $('.acts li:last-child input').focus(); }
  else if (b.id === 'addline') { draft.lines.push(line()); touch(true); }
  else if (d.go) { if (!leave()) return; dirty = false; chosen[d.go] = d.to; location.hash = d.go; }
  else if (b.id === 'save') save(false);
  else if (b.id === 'retire' && leave()) save(true);
});

const first = await call();
if (first?.problem) $('#list').innerHTML = `<p class="none">${esc(first.problem)}</p>`;
else if (first) { book = first; show(); }
