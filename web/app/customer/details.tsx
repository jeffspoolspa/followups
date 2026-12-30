import { sections, type Section } from '@/lib/catalog';
import css from './customer-page.module.css';

/** The sections of a details template, as the customer reads them. */
export const Sections = ({ of }: { of: Section[] }) => of.map(({ about, text }) => <section key={about}><h5>{sections[about]}</h5>
  {about === 'WhatsIncluded' ? <ul>{text.split('\n').filter(line => line.trim()).map((line, n) => <li key={n}><svg viewBox="0 0 16 16" aria-hidden="true"><path d="M3 8.5l3.3 3.3L13 4.5" /></svg>{line}</li>)}</ul> : <p>{text}</p>}</section>);

export const DetailsPreview = ({ sections }: { sections: Section[] }) => (
  <div className={css.page}><div className={`${css.card} ${css.details}`}><Sections of={sections} /></div></div>);
