const paths = { up: 'M12 19V5M6 11l6-6 6 6', down: 'M12 5v14M6 13l6 6 6-6', remove: 'M6 6l12 12M18 6L6 18', more: 'M5 12h.01M12 12h.01M19 12h.01',
  bold: 'M7 5h6a3.5 3.5 0 010 7H7zM7 12h7a3.5 3.5 0 010 7H7z', italic: 'M10 5h7M7 19h7M14 5l-4 14', bullets: 'M9 6h11M9 12h11M9 18h11M4.5 6h.01M4.5 12h.01M4.5 18h.01',
  numbers: 'M10 6h10M10 12h10M10 18h10M4 5l1.5-1v5M4 15.5a1.5 1.5 0 112.6 1L4 20h3', link: 'M10 14a4 4 0 005.7 0l3-3A4 4 0 0013 5.300l-1 1M14 10a4 4 0 00-5.700 0l-3 3A4 4 0 0011 18.700l1-1',
  photo: 'M4 5h16v14H4zM4 16l5-5 4 4 2-2 5 5M15.500 9h.01' };

export function IconButton({ icon, label, onClick, disabled, open, on }: { open?: boolean; on?: boolean; icon: keyof typeof paths; label: string; onClick: () => void; disabled?: boolean }) {
  return <button className="icon" type="button" aria-label={label} title={on === undefined ? undefined : label} aria-expanded={open} aria-pressed={on} onClick={onClick} disabled={disabled}><svg viewBox="0 0 24 24" aria-hidden="true"><path d={paths[icon]} /></svg></button>;
}
