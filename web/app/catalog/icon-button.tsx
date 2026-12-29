const paths = { up: 'M12 19V5M6 11l6-6 6 6', down: 'M12 5v14M6 13l6 6 6-6', remove: 'M6 6l12 12M18 6L6 18' };

export function IconButton({ icon, label, onClick, disabled }: { icon: keyof typeof paths; label: string; onClick: () => void; disabled?: boolean }) {
  return <button className="icon" type="button" aria-label={label} onClick={onClick} disabled={disabled}><svg viewBox="0 0 24 24" aria-hidden="true"><path d={paths[icon]} /></svg></button>;
}
