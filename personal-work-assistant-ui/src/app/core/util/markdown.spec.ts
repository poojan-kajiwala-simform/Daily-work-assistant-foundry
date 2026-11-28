import { renderMarkdown } from './markdown';

describe('renderMarkdown', () => {
  it('renders headings, bullets, paragraphs and inline formatting', () => {
    const html = renderMarkdown('# Title\n\n## 1. Work completed\n\n- **Shipped** the endpoint\n- _Reviewed_ docs\n\nNo information recorded.');

    expect(html).toContain('<h1>Title</h1>');
    expect(html).toContain('<h2>1. Work completed</h2>');
    expect(html).toContain('<ul><li><strong>Shipped</strong> the endpoint</li><li><em>Reviewed</em> docs</li></ul>');
    expect(html).toContain('<p>No information recorded.</p>');
  });

  it('escapes HTML so model or note text can never inject markup', () => {
    const html = renderMarkdown('- <img src=x onerror=alert(1)>\n\n<script>alert(1)</script>');

    expect(html).not.toContain('<img');
    expect(html).not.toContain('<script');
    expect(html).toContain('&lt;img src=x onerror=alert(1)&gt;');
  });

  it('turns record tags into small citations and keeps numbered lists as bullets', () => {
    const html = renderMarkdown('1. Fix the bug [T12]\n2. Email Priya [N5]');

    expect(html).toContain('<sup class="cite">T12</sup>');
    expect(html).toContain('<sup class="cite">N5</sup>');
    expect(html.match(/<li>/g)?.length).toBe(2);
  });

  it('joins wrapped lines into one paragraph and separates blocks', () => {
    expect(renderMarkdown('first line\nsecond line\n\nnext paragraph')).toBe('<p>first line second line</p><p>next paragraph</p>');
  });
});
