import { useEditorState, type Editor } from '@tiptap/react';
import { useRef, useState, useTransition } from 'react';
import { IconButton } from '@/app/icon-button';
import { linkTo } from '@/lib/rich-text';
import { keepPhoto } from './actions';
import { smaller } from './smaller';

/** The tools for the section being written. */
export function FormatBar({ editor }: { editor: Editor | null }) {
  const on = useEditorState({ editor, selector: ({ editor: e }) => e && {
    bold: e.isActive('bold'), italic: e.isActive('italic'), bullets: e.isActive('bulletList'), numbers: e.isActive('orderedList'),
    link: e.isActive('link'), canLink: e.isActive('link') || !e.state.selection.empty,
  } });
  const [linking, setLinking] = useState<string>();
  const [problem, setProblem] = useState<string>();
  const [adding, startAdding] = useTransition();
  const file = useRef<HTMLInputElement>(null);
  const chain = () => editor!.chain().focus();

  const add = (picked: File) => startAdding(async () => {
    setProblem(undefined);
    const photo = await smaller(picked).catch(() => null);
    if (!photo) return setProblem('This photo can’t be opened. Use a JPEG or PNG.');
    const form = new FormData();
    form.set('photo', photo.jpeg);
    const kept = await keepPhoto(form).catch(() => ({ problem: 'Can’t reach the server. Check your connection and try again.' }));
    if ('problem' in kept) return setProblem(kept.problem);
    if (editor!.isDestroyed) return;
    const { $to } = editor!.state.selection;   // after what is being written, never in the middle of it
    editor!.chain().insertContentAt($to.depth ? $to.after(1) : $to.pos, { type: 'photo', attrs: { id: kept.got.id, width: photo.width, height: photo.height } }).run();
  });

  const link = () => {
    const href = linkTo(linking!);
    if (!href) return setProblem('Enter a web address, such as example.com.');
    chain().extendMarkRange('link').setLink({ href }).run();
    setLinking(undefined);
    setProblem(undefined);
  };

  // Pressing a tool leaves the selection where it is
  return <div className="format" role="toolbar" aria-label="Formatting" onMouseDown={e => { if (!(e.target instanceof HTMLInputElement)) e.preventDefault(); }}>
    <IconButton icon="bold" label="Bold" on={!!on?.bold} disabled={!on} onClick={() => chain().toggleBold().run()} />
    <IconButton icon="italic" label="Italic" on={!!on?.italic} disabled={!on} onClick={() => chain().toggleItalic().run()} />
    <IconButton icon="bullets" label="Bullets" on={!!on?.bullets} disabled={!on} onClick={() => chain().toggleBulletList().run()} />
    <IconButton icon="numbers" label="Numbered steps" on={!!on?.numbers} disabled={!on} onClick={() => chain().toggleOrderedList().run()} />
    <IconButton icon="link" label={on?.link ? 'Remove link' : 'Link the selected words'} on={!!on?.link} disabled={!on?.canLink}
      onClick={() => on!.link ? chain().extendMarkRange('link').unsetLink().run() : setLinking('')} />
    <IconButton icon="photo" label="Add a photo" on={false} disabled={!on || adding} onClick={() => file.current!.click()} />
    <input ref={file} type="file" accept="image/*" hidden aria-label="Photo" onChange={e => { const picked = e.target.files?.[0]; e.target.value = ''; if (picked) add(picked); }} />
    {adding && <span role="status" className="hint-inline">Adding the photo</span>}
    {linking !== undefined && <form onSubmit={e => { e.preventDefault(); link(); }} onKeyDown={e => { if (e.key === 'Escape') { setLinking(undefined); editor?.commands.focus(); } }}>
      <input className="f" autoFocus aria-label="Web address" placeholder="Web address" value={linking} onChange={e => setLinking(e.target.value)} /><button className="pill gray">Add link</button></form>}
    {problem && <span role="alert" className="bad">{problem}</span>}
  </div>;
}
