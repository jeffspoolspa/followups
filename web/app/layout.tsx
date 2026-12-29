import type { Metadata } from 'next';
import local from 'next/font/local';
import type { ReactNode } from 'react';
import './globals.css';

const figtree = local({ src: './figtree.woff2', weight: '300 900', variable: '--figtree' });

export const metadata: Metadata = { title: 'Follow-ups', robots: { index: false } };

export default ({ children }: { children: ReactNode }) => <html lang="en" className={figtree.variable}><body>{children}</body></html>;
