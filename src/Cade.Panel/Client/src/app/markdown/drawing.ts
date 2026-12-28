const kinds = [
  { id: 'flowchart', loader: () => import('@mermaid-js/diagram-flowchart') },
  { id: 'sequence', loader: () => import('@mermaid-js/diagram-sequence') },
  { id: 'state', loader: () => import('@mermaid-js/diagram-state') },
  { id: 'class', loader: () => import('@mermaid-js/diagram-class') },
  { id: 'er', loader: () => import('@mermaid-js/diagram-er') },
];

let loading: ReturnType<typeof load> | undefined;
let drawings = 0;

addEventListener('message', async ({ data }: MessageEvent<string>) => {
  try {
    postMessage(await render(data));
  } catch {
    postMessage(null);
  }
});

async function render(text: string): Promise<string> {
  loading ??= load();
  const mermaid = await loading;

  drawings++;
  const { svg } = await mermaid.render(`cade-diagram-${drawings}`, text);
  return svg;
}

async function load() {
  const { default: mermaid } = await import('@mermaid-js/mermaid-base');
  mermaid.initialize({
    securityLevel: 'stricter',
    theme: 'dark',
    output: { cssVariables: false },
    flowchart: { useMaxWidth: false },
    sequence: { useMaxWidth: false },
    state: { useMaxWidth: false },
    class: { useMaxWidth: false },
    er: { useMaxWidth: false },
  });
  await mermaid.registerPlugins(kinds);
  return mermaid;
}
