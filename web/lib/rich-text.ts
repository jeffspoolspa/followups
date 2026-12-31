/** The text of a details section, as the editor holds it. Its own format is described in src/Domain/Catalogs/DetailsTemplate.cs. */
export type Node = { type: string; text?: string; attrs?: Record<string, unknown>; marks?: Mark[]; content?: Node[] };
type Mark = { type: string; attrs?: Record<string, unknown> };
export type Photo = { id: string; width: number; height: number; caption: string };

const safe = /^(https?:\/\/|mailto:|tel:)[^\s()]+$/i;
/** What was typed as a link, or nothing if it can't be one. */
export function linkTo(typed: string): string | undefined {
  const to = typed.trim().replaceAll('(', '%28').replaceAll(')', '%29');
  if (safe.test(to)) return to;
  if (/^[^\s@/]+@[^\s@/]+\.\w+$/.test(to)) return `mailto:${to}`;
  if (/^[\w-]+(\.[\w-]+)+(\/\S*)?$/.test(to)) return `https://${to}`;
}

const any = String.raw`(?:\\.|[^\\])+?`;
const marked = new RegExp(String.raw`\\(.)|\*\*(${any})\*\*|_(${any})_|\[(${any})\]\(([^\s()]+)\)`);
const photo = /^!\[(.*)\]\(photo:([0-9a-f-]{36})\/(\d+)x(\d+)\)$/;

export function toDoc(text: string): Node {
  const blocks: Node[] = [];
  for (const line of text.split('\n').map(l => l.trim()).filter(Boolean)) {
    const [, caption, id, width, height] = photo.exec(line) ?? [];
    if (id) { blocks.push({ type: 'photo', attrs: { id, width: Number(width), height: Number(height), caption: plain(caption!) } }); continue; }
    const list = line.startsWith('- ') ? 'bulletList' : /^\d+\. /.test(line) ? 'orderedList' : undefined;
    const paragraph = { type: 'paragraph', content: inline(list ? line.slice(line.indexOf(' ') + 1) : line, []) };
    if (!list) { blocks.push(paragraph); continue; }
    if (blocks.at(-1)?.type !== list) blocks.push({ type: list, content: [] });
    blocks.at(-1)!.content!.push({ type: 'listItem', content: [paragraph] });
  }
  return { type: 'doc', content: blocks.length ? blocks : [{ type: 'paragraph' }] };
}

export const toText = (doc: Node): string => (doc.content ?? []).flatMap(block => {
  if (block.type === 'photo') { const { id, width, height, caption } = block.attrs as Photo; return `![${kept(caption.trim())}](photo:${id}/${width}x${height})`; }
  const lines = block.content?.map(item => written(item.content?.[0]?.content)) ?? [];
  if (block.type === 'bulletList') return lines.filter(Boolean).map(l => `- ${l}`);
  if (block.type === 'orderedList') return lines.filter(Boolean).map((l, n) => `${n + 1}. ${l}`);
  return written(block.content).replace(/^(-|\d+\.)(?= )/, start => `${start.slice(0, -1)}\\${start.at(-1)}`) || [];
}).join('\n');

const kept = (text: string) => text.replace(/[\\*_[\]]/g, '\\$&').replace(/\s+/g, ' ');
const plain = (text: string) => text.replace(/\\(.)/g, '$1');

const written = (nodes: Node[] = []) => nodes.map(({ text = '', marks = [] }) => {
  const has = (type: string) => marks.find(m => m.type === type);
  let said = kept(text);
  if (!said.trim()) return said;
  if (has('italic')) said = `_${said}_`;
  if (has('bold')) said = `**${said}**`;
  const href = has('link')?.attrs?.href;
  return typeof href === 'string' && safe.test(href) ? `[${said}](${href})` : said;
}).join('').trim();

function inline(text: string, marks: Mark[]): Node[] {
  const got = marked.exec(text);
  if (!got) return text ? [{ type: 'text', text, marks }] : [];
  const [whole, as, bold, italic, label, href] = got;
  const inside = as !== undefined ? [{ type: 'text', text: as, marks }]
    : bold !== undefined ? inline(bold, [...marks, { type: 'bold' }])
    : italic !== undefined ? inline(italic, [...marks, { type: 'italic' }])
    : inline(label!, safe.test(href!) ? [...marks, { type: 'link', attrs: { href } }] : marks);
  return joined([...inline(text.slice(0, got.index), marks), ...inside, ...inline(text.slice(got.index + whole.length), marks)]);
}

const joined = (nodes: Node[]) => nodes.reduce<Node[]>((all, next) => {
  const last = all.at(-1);
  if (last && JSON.stringify(last.marks) === JSON.stringify(next.marks)) all[all.length - 1] = { ...last, text: last.text! + next.text! };
  else all.push(next);
  return all;
}, []);
