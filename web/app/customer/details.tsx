import { sections, type Section } from '@/lib/catalog';
import { RichText } from './rich-text';
import css from './customer-page.module.css';

/** The sections of a details template, as the customer reads them. */
export const Sections = ({ of }: { of: Section[] }) => of.map(({ about, text }) => 
  <section key={about} className={about === 'WhatsIncluded' ? css.checks : undefined}><h5>{sections[about]}</h5><RichText text={text} /></section>);

export const DetailsPreview = ({ sections }: { sections: Section[] }) => (
  <div className={css.page}><div className={`${css.card} ${css.details}`}><Sections of={sections} /></div></div>);
