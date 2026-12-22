// The customer's page. It names no customer. The look is a placeholder until Carter approves the new design.
import { html, raw } from "hono/html";
import { catalog } from "./catalog.ts";
import { approvedItems, money, total, type Item, type Offer } from "./offer.ts";

const phone = html`<a href="tel:+19125540636">(912) 554-0636</a>`;

export const openPage = (offer: Offer) => shell("Approve Service", html`
  <p class="small">${offer.address}</p>
  <form method="post">
    ${offer.items.map(item => card(item, true))}
    <button>Approve for ${money(total(offer.items))}</button>
  </form>
  ${choosing}
  <p class="small">Approving authorizes this work. You are not charged today; the work is billed after it is completed.</p>
  <p class="small">Questions? Call the office at ${phone}.</p>`);

export const approvedPage = (offer: Offer) => {
  const left = offer.items.filter(item => !item.approved);
  return shell("Service Approved", html`
    <p>Thank you. We have your approval and the office will schedule the work.</p>
    <p class="small">${offer.address}</p>
    ${approvedItems(offer).map(item => card(item, false))}
    ${left.length ? html`<p class="small">Not approved: ${left.map(item => catalog[item.kind].title).join(", ")}.</p>` : ""}
    <p class="small">To change or cancel, call the office at ${phone}.</p>`);
};

export const closedPage = () => shell("Link No Longer Active", html`
  <p>This approval link has expired or is no longer active. Please call the office at ${phone} and we will help you.</p>`);

const card = (item: Item, choose: boolean) => html`
  <div class="card">
    <label class="row"><strong>${choose
      ? html`<input type="checkbox" name="item" value="${item.kind}" data-cents="${item.priceCents}" checked> ` : ""}${catalog[item.kind].title}</strong>
      <strong class="price">${money(item.priceCents)}</strong></label>
    <ul>${catalog[item.kind].includes.map(line => html`<li>${line}</li>`)}</ul>
  </div>`;

// The button carries the total of what is ticked and waits for a tick. The server decides either way.
const choosing = raw(`<script>
  const form = document.querySelector("form"), button = form.querySelector("button"), boxes = [...form.querySelectorAll("input")];
  const show = () => {
    const cents = boxes.reduce((sum, box) => sum + (box.checked ? Number(box.dataset.cents) : 0), 0);
    button.disabled = !boxes.some(box => box.checked);
    button.textContent = button.disabled ? "Select an item to approve" : "Approve for $" + (cents / 100)
      .toLocaleString("en-US", { minimumFractionDigits: cents % 100 ? 2 : 0, maximumFractionDigits: 2 });
  };
  form.addEventListener("change", show);
  form.addEventListener("submit", () => { button.disabled = true; });
  show();
</script>`);

const shell = (title: string, body: unknown) => html`<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="robots" content="noindex"><title>${title}</title>
<style>
  body{margin:0;padding:24px 12px;background:#EEF2F6;color:#1C2733;font:16px/24px "Helvetica Neue",Helvetica,Arial,sans-serif}
  main{max-width:480px;margin:0 auto;background:#fff;border-radius:8px;padding:24px}
  img{display:block;margin:0 auto 16px} h1{margin:0 0 16px;padding-top:20px;border-top:3px solid #2F4A8A;font-size:20px;color:#2F4A8A}
  .card{border:1px solid #E3E8EE;border-radius:6px;padding:16px;margin:16px 0}
  .row{display:flex;justify-content:space-between;gap:16px} .price{color:#2F4A8A;font-size:20px}
  input{width:20px;height:20px;margin:0 6px 0 0;vertical-align:-4px;accent-color:#2F4A8A}
  ul{margin:12px 0 0;padding-left:20px} li{margin-bottom:6px} .small{font-size:14px;line-height:20px;color:#52606D}
  button{width:100%;padding:14px;border:0;border-radius:6px;background:#2F4A8A;color:#fff;font:inherit;font-weight:700;cursor:pointer}
  button:disabled{opacity:.6} button:focus-visible{outline:3px solid #8FA6DC;outline-offset:2px} a{color:#2F4A8A;white-space:nowrap}
</style></head>
<body><main><img src="https://vvprodiuwraceabviyes.supabase.co/storage/v1/object/public/email-assets/psa-logo-email.png" width="90" height="90" alt="Jeff's Pool &amp; Spa Service"><h1>${title}</h1>${body}</main></body></html>`;
