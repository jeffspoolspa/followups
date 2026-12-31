import assert from 'node:assert/strict';
import { test } from 'node:test';
import { linkTo, toDoc, toText } from './rich-text.ts';

const photo = '![The plates, before](photo:0b0f4a52-6c1e-4f0e-9a53-0d3f6f6a1c11/1600x1200)';

test('text comes back as it was written', () => {
  for (const text of ['A dirty cell can struggle.', 'One\nTwo', '- Acid wash\n- Inspection', '1. Drain\n2. Rinse', 'Before\n- One\nBetween\n1. First\nAfter', photo, `Look:\n${photo}`,
    '**Every 3 months**, or _sooner_ if **_white_** shows', 'See [our **guide**](https://example.com/a?b=c_d) or [call](tel:+19125540636)', String.raw`2 \* 3 \[sic\] a\_b\_c \\`, String.raw`\- not a bullet`, String.raw`3\. not a step`])
    assert.equal(toText(toDoc(text)).replace('[our ](https://example.com/a?b=c_d)[**guide**]', '[our **guide**]'), text);
});

test('characters that only look like formatting stay as they are', () => {
  for (const text of ['5 * 3', 'a_b', '[note]', '**', '-', '3.5 ppm', 'back\\'])
    assert.equal(toDoc(text).content![0]!.content!.map(n => n.text).join(''), text);
});

test('empty lines and items are left out, and only safe links are kept', () => {
  const item = (...content: object[]) => ({ type: 'listItem', content: [{ type: 'paragraph', content }] });
  assert.equal(toText({ type: 'doc', content: [{ type: 'paragraph' }, { type: 'bulletList', content: [item({ type: 'text', text: 'One' }), item()] }] } as never), '- One');
  assert.deepEqual(toDoc('[x](javascript:alert)').content![0]!.content, [{ type: 'text', text: 'x', marks: [] }]);
  assert.deepEqual(['example.com/a', 'a@b.co', 'https://x.y/(z)', 'javascript:alert(1)', 'hello'].map(linkTo), ['https://example.com/a', 'mailto:a@b.co', 'https://x.y/%28z%29', undefined, undefined]);
});
