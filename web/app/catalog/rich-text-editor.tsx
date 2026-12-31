import { EditorContent, Node, NodeViewWrapper, ReactNodeViewRenderer, useEditor, type Editor, type NodeViewProps } from '@tiptap/react';
import { ListItem } from '@tiptap/extension-list';
import StarterKit from '@tiptap/starter-kit';
import { useEffect, useRef } from 'react';
import { IconButton } from '@/app/icon-button';
import { linkTo, toDoc, toText, type Photo } from '@/lib/rich-text';

const PhotoBlock = Node.create({
  name: 'photo', group: 'block', atom: true, draggable: true,
  addAttributes: () => ({ id: {}, width: {}, height: {}, caption: { default: '' } }),
  parseHTML: () => [{ tag: 'img[data-photo]', getAttrs: img => ({ id: img.dataset.photo, width: Number(img.getAttribute('width')), height: Number(img.getAttribute('height')), caption: img.getAttribute('alt') }) }],
  renderHTML: ({ node: { attrs } }) => ['img', { 'data-photo': attrs.id, src: `/photo/${attrs.id}`, width: attrs.width, height: attrs.height, alt: attrs.caption }],
  addNodeView: () => ReactNodeViewRenderer(PhotoView, { stopEvent: ({ event }) => event.target instanceof HTMLElement && !!event.target.closest('input,button') }),
});

function PhotoView({ node, updateAttributes, deleteNode }: NodeViewProps) {
  const { id, width, height, caption } = node.attrs as Photo;
  return <NodeViewWrapper as="figure">
    <img data-drag-handle src={`/photo/${id}`} width={width} height={height} alt="" />
    <IconButton icon="remove" label="Remove photo" onClick={deleteNode} />
    <input className="f" aria-label="Caption" placeholder="Caption (optional)" value={caption} onChange={e => updateAttributes({ caption: e.target.value })} />
  </NodeViewWrapper>;
}

// Only what the text's own format can keep, so pasting from elsewhere brings nothing else in
const extensions = [
  StarterKit.configure({ blockquote: false, code: false, codeBlock: false, hardBreak: false, heading: false, horizontalRule: false, listItem: false, strike: false, underline: false,
    link: { openOnClick: false, isAllowedUri: url => linkTo(url) !== undefined } }),
  ListItem.extend({ content: 'paragraph' }), PhotoBlock,
];

/** Where the text of one section is written. The tools are in FormatBar, for whichever section is being written. */
export function RichTextEditor({ text, labelledBy, change, writing }: { text: string; labelledBy: string; change: (to: string) => void; writing: (editor: Editor) => void }) {
  const last = useRef(text);
  const editor = useEditor({
    extensions, content: toDoc(text), immediatelyRender: false,
    editorProps: { attributes: { role: 'textbox', 'aria-multiline': 'true', 'aria-labelledby': labelledBy } },
    onFocus: ({ editor }) => writing(editor),
    onUpdate: ({ editor }) => { const now = toText(editor.getJSON() as never); if (now !== last.current) { last.current = now; change(now); } },
  });
  useEffect(() => {   // put back to what was saved
    if (!editor || text === last.current) return;
    last.current = text;
    editor.commands.setContent(toDoc(text), { emitUpdate: false });
  }, [editor, text]);
  return <EditorContent className="write-up" editor={editor} />;
}
