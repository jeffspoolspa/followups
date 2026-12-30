# Windmill: f/maintenance/sync_airtable_tickets (a copy is in the followups repo, tools/)
#
# Until the technicians' new form is live: every 10 minutes, sends Brunswick's Airtable tickets to the new follow-ups page.
# One way. It never writes to Airtable or JPS Internal, and the page only ever adds (SyncTickets in the followups repo).
#
# requirements:
# wmill
# requests
# supabase

import datetime
import hashlib
import re
import uuid
from zoneinfo import ZoneInfo

import requests
import wmill
from f.maintenance.backfill_follow_ups_from_airtable import AIRTABLE_URL, _at_key, _sb, build_maps, match_customer, match_tech, norm

PAGE = "https://followups-api-production.up.railway.app/api/sync"
SINCE = "2026-12-01"  # nothing older was open in Brunswick on 12/30
OFFICE = ZoneInfo("America/New_York")
WHO = {"CG": "Carter", "ZT": "Zach"}
SAME = {"rec1rMTr0EqYscYKM": "recpEJ34bbc1GDSIb"}  # loaded on 12/29 as one follow-up
SETTLING = datetime.timedelta(minutes=10)  # the form's copy to Airtable is linked back to its row a moment later


def tidy(text):
    return re.sub(r"\n{2,}", "\n", (text or "").strip())


def moment(text):
    return datetime.datetime.fromisoformat(text.replace("Z", "+00:00"))


def follow_up_id(record, reported):
    """The same id the first load gave: the time reported, then the Airtable record."""
    b = bytearray(int(reported.timestamp() * 1000).to_bytes(6, "big") + hashlib.sha256(record.encode()).digest()[:10])
    b[6], b[8] = b[6] & 15 | 0x70, b[8] & 63 | 0x80
    return str(uuid.UUID(bytes=bytes(b)))


def day(month, date, now):
    """Notes give no year: the latest one that isn't in the future."""
    for year in (now.year, now.year - 1):
        try:
            found = datetime.date(year, month, date)
        except ValueError:
            continue
        if found <= now.astimezone(OFFICE).date():
            return found
    return None


def office_notes(text, reported, now):
    """Airtable keeps one block, newest first, each entry '12/28 CG - words'. Gives them oldest first. Only the day is known."""
    got = []
    for line in tidy(text).split("\n"):
        line = line.strip()
        if not line:
            continue
        m = re.match(r"(\d{1,2})/(\d{1,2})(?:/\d{2,4})?\s+([A-Za-z]{2})\b\s*-?\s*(.*)", line)
        if m and m[3].upper() in WHO:
            got.append([day(int(m[1]), int(m[2]), now), WHO[m[3].upper()], m[4].strip()])
        elif got:
            got[-1][2] += "\n" + line
        else:
            got.append([None, "Airtable", line])
    out = []
    for k, (on, by, words) in enumerate(reversed(got)):
        at = datetime.datetime.combine(on, datetime.time(12), OFFICE) if on else now
        at = min(max(at, reported), now) + datetime.timedelta(seconds=k + 1)
        out.append({"by": by, "at": at.isoformat(), "text": words.strip()})
    return [n for n in out if n["text"]]


def airtable():
    head, offset, records = {"Authorization": f"Bearer {_at_key()}"}, None, []
    while True:
        ask = {"pageSize": 100, "filterByFormula": f"AND({{Office}}='Brunswick', IS_AFTER(CREATED_TIME(), '{SINCE}'))"}
        if offset:
            ask["offset"] = offset
        answer = requests.get(AIRTABLE_URL, headers=head, params=ask, timeout=60)
        answer.raise_for_status()
        records += answer.json()["records"]
        offset = answer.json().get("offset")
        if not offset:
            return records


def rows_for(sb, records):
    """JPS Internal's row for each ticket: who the customer is in ION, who reported it, when, and its photos."""
    ids, rows = [r["id"] for r in records], {}
    for at in range(0, len(ids), 100):
        for row in (sb.schema("maintenance").table("follow_ups").select("id,airtable_record_id,source,created_at,customer_id,tech_employee_id,media")
                    .in_("airtable_record_id", ids[at:at + 100]).execute().data):
            rows[row["airtable_record_id"]] = row
    return rows


def named(sb, table, fields, ids):
    ids, out = sorted({i for i in ids if i}), {}
    for at in range(0, len(ids), 100):
        out.update({r["id"]: r for r in sb.table(table).select(fields).in_("id", ids[at:at + 100]).execute().data})
    return out


def main(dry_run: bool = True):
    now = datetime.datetime.now(datetime.timezone.utc)
    sb = _sb()
    records = [r for r in airtable() if now - moment(r["createdTime"]) > SETTLING]
    rows = rows_for(sb, records)

    # Typed into Airtable by hand and not copied to JPS Internal yet: find the customer the way that copy does
    maps = None
    for r in records:
        if r["id"] in rows:
            continue
        maps = maps or build_maps(sb)
        fields = r["fields"]
        rows[r["id"]] = {"id": None, "source": "typed", "customer_id": match_customer(fields.get("Customer Name"), fields.get("Phone Number"), maps)[0],
                         "tech_employee_id": match_tech(fields.get("Tech Name"), r["createdTime"][:10], maps)[0], "media": []}
    customers = named(sb, "Customers", "id,display_name,ion_cust_id", [r["customer_id"] for r in rows.values()])
    people = named(sb, "employees", "id,first_name,last_name", [r["tech_employee_id"] for r in rows.values()])

    tickets, left_out, from_form = {}, [], 0
    for r in sorted(records, key=lambda r: r["id"] in SAME):
        fields, row = r["fields"], rows[r["id"]]
        if row["id"] and uuid.UUID(row["id"]).version == 7:  # the new form saved it in the page itself
            from_form += 1
            continue
        status = set(fields.get("Status") or [])
        closed = "Done" if "Done" in status else "Scheduled" if "Scheduled" in status else None
        customer = customers.get(row["customer_id"])
        name = fields.get("Customer Name") or ""
        # A name typed by hand is matched by its spelling, so only a sure match comes in
        sure = customer and customer["ion_cust_id"] and (row["source"] == "app" or norm(name) == norm(customer["display_name"]))
        if not sure:
            if not closed:
                left_out.append({"record": r["id"], "customer": name, "why": "no sure match to an ION customer"})
            continue
        reported = moment(row["created_at"]) if row["source"] == "app" else moment(r["createdTime"])
        person = people.get(row["tech_employee_id"])
        ticket = {
            "id": follow_up_id(r["id"], reported),
            "customer": {"id": customer["ion_cust_id"], "name": customer["display_name"]},
            "technician": f"{person['first_name']} {person['last_name']}".strip() if person else fields.get("Tech Name"),
            "reportedAt": reported.isoformat(), "equipmentOff": fields.get("Equipment Off?") == "TRUE",
            "label": (fields.get("Issue") or "Other").strip(), "note": tidy(fields.get("Description of Issue")),
            "photos": [m["path"] for m in row["media"] or [] if m.get("path")],
            "notes": office_notes(fields.get("Next Steps"), reported, now), "closed": closed,
        }
        if r["id"] not in SAME:
            tickets[r["id"]] = ticket
        elif SAME[r["id"]] in tickets:  # closed only when both are
            kept = tickets[SAME[r["id"]]]
            kept["notes"] += [n for n in ticket["notes"] if n["text"] not in {k["text"] for k in kept["notes"]}]
            kept["closed"] = kept["closed"] and closed and min(kept["closed"], closed, key=["Scheduled", "Done"].index)

    sending = list(tickets.values())
    seen = {"tickets": len(sending), "open": sum(not t["closed"] for t in sending), "from_new_form": from_form, "left_out": left_out}
    if dry_run:
        return {**seen, "would_send": [t for t in sending if not t["closed"]]}
    answer = requests.post(PAGE, json=sending, headers={"X-Sync-Key": wmill.get_variable("f/maintenance/followups_sync_key")}, timeout=60)
    answer.raise_for_status()
    return {**seen, **answer.json()}
