import type { ReactNode } from 'react';
import { toDoc, type Node, type Photo } from '@/lib/rich-text';

/** Formatted text as the customer reads it. */
export const RichText = ({ text }: { text: string }) => shown(toDoc(text).content);

const shown = (nodes: Node[] = []) => nodes.map((node, n) => <Shown key={n} node={node} />);

function Shown({ node }: { node: Node }): ReactNode {
  if (node.type === 'paragraph') return <p>{shown(node.content)}</p>;
  if (node.type === 'bulletList') return <ul>{shown(node.content)}</ul>;
  if (node.type === 'orderedList') return <ol>{shown(node.content)}</ol>;
  if (node.type === 'listItem') return <li>{shown(node.content?.[0]?.content)}</li>;
  if (node.type === 'photo') return <Figure of={node.attrs as Photo} />;
  return (node.marks ?? []).reduceRight<ReactNode>((inside, { type, attrs }) =>
    type === 'bold' ? <strong>{inside}</strong> : type === 'italic' ? <i>{inside}</i> : <a href={String(attrs?.href)} target="_blank" rel="noreferrer">{inside}</a>, node.text);
}

const Figure = ({ of }: { of: Photo }) => <figure><img src={`/photo/${of.id}`} width={of.width} height={of.height} alt={of.caption ? '' : 'Photo'} />{of.caption && <figcaption>{of.caption}</figcaption>}</figure>;
