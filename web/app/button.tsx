'use client';
import { useLinkStatus } from 'next/link';
import { createContext, use, useEffect, useState, type ComponentProps } from 'react';
import { useFormStatus } from 'react-dom';

/** Whether something was asked of the server and hasn't come back yet. */
export const Working = createContext(false);

/** A button that asks the server for something. While that runs, none of these can be pressed, and the one that was shows a ring in place of its words. */
export function Button({ disabled, onClick, ...rest }: ComponentProps<'button'>) {
  const inForm = useFormStatus().pending, working = use(Working) || inForm;
  const [pressed, setPressed] = useState(false);
  useEffect(() => {
    if (!pressed || working) return;
    const wait = setTimeout(() => setPressed(false));   // a press submits its form only after the click
    return () => clearTimeout(wait);
  }, [pressed, working]);
  return <button {...rest} disabled={disabled || working} aria-busy={pressed && working || undefined} onClick={e => { setPressed(true); onClick?.(e); }} />;
}

/** Goes inside a link, and shows while its page is on the way. */
export const LinkRing = () => useLinkStatus().pending && <i className="ring" role="status" aria-label="Loading" />;
