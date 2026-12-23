// What can be put on a link: one entry per kind of work, in the customer's and the technician's words.
// ION's ids for a kind are in ion.ts, never here.

export type Kind = "salt_cell_clean";

export type Work = {
  equipment: string;
  /** What can be reported on it: the fixed wording of the follow-up email's issue list. */
  findings: string[];
  title: string;
  priceCents: number;
  /** One sentence that fits every finding. */
  why: string;
  /** What the customer is promised. The technician's note covers each of these, so change the two together. */
  includes: string[];
  separate: string;
  howOften: string;
  /** Plain bullets: nothing can be ticked in a work order. */
  techNote: string;
};

/** The offices whose customers may be sent a link (Carter, 2026-12-22: "stat with bwk and st marys only"). */
export const offices = ["Brunswick", "St. Marys"];

export const catalog: Record<Kind, Work> = {
  salt_cell_clean: {
    equipment: "Salt cell",
    findings: [
      "Visible calcium build-up", "Check cell light on", "Salt reading does not match test", "Not producing chlorine",
      "Off due to cold water", "Low salt level", "Leaking",
    ],
    title: "Salt cell clean and inspection",
    priceCents: 5000,
    why: "A dirty cell can struggle to produce chlorine, leaving the pool unsanitized and putting strain on the cell, which reduces its life.",
    includes: [
      "Acid wash to remove calcium build-up from the plates",
      "Inspection of the plates, wiring and housing for early signs of wear or damage",
    ],
    separate: "Cleaning requires careful handling to avoid damaging the cell's electrical components. It is done by a technician trained in cell cleaning who knows what to look for during the inspection.",
    howOften: "Every 3 months. Sooner if you notice low chlorine levels, inconsistent salt readings, visible build-up or error codes on the cell display.",
    techNote: `SALT CELL CLEAN AND INSPECTION

Clean
- Turn power off before removing the cell
- Acid wash until the calcium is off the plates
- Keep acid and water off the plug and electrical connections

Inspect
- Plates: leftover buildup, worn, bent or missing coating
- Wiring: damaged cord or plug, corrosion, burn marks
- Housing: cracks, worn unions or o-rings

Before leaving
- Cell reinstalled with no leaks
- Power on, cell producing, no error codes
- Compare the panel's salt reading to a water test

In your notes: cell model, salt readings, and any wear or damage found. Attach photos of the plates before and after.`,
  },
};

export const isKind = (value: unknown): value is Kind => typeof value === "string" && Object.hasOwn(catalog, value);
