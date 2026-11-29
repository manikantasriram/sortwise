// Small inline icon set (stroke icons, 24px grid). Inline SVG = no icon font, no extra request.
const paths: Record<string, string> = {
  bolt: 'M13 2 4 14h7l-1 8 9-12h-7l1-8Z',
  tag: 'M3 12V4a1 1 0 0 1 1-1h8l9 9-9 9-9-9Zm5-4.5h.01',
  sliders: 'M4 6h10M18 6h2M4 12h4M12 12h8M4 18h12M20 18h0M14 4v4M8 10v4M16 16v4',
  undo: 'M9 14 4 9l5-5M4 9h10.5a5.5 5.5 0 0 1 0 11H11',
  wand: 'm15 4 5 5M4 20l11-11M14 3l1 2 2 1-2 1-1 2-1-2-2-1 2-1 1-2ZM19 12l.7 1.3L21 14l-1.3.7L19 16l-.7-1.3L17 14l1.3-.7L19 12Z',
  lock: 'M6 11h12v10H6zM8 11V7a4 4 0 0 1 8 0v4',
  copy: 'M9 9h11v11H9zM5 15H4V4h11v1',
  broom: 'm14 4 6 6M4 20l7.5-7.5M9 15l-4 1-1 4 4-1 1-4Zm2.5-2.5 3-3 2 2-3 3',
  rename: 'M4 7V5h16v2M9 19h6M12 5v14',
  image: 'M4 5h16v14H4zM4 15l4-4 5 5 3-3 4 4M15 9h.01',
  pdf: 'M7 3h7l5 5v13H7zM14 3v5h5M9.5 13h5M9.5 17h5',
  tray: 'M4 13h4l2 3h4l2-3h4M4 13l2-8h12l2 8v6H4z',
  folder: 'M3 6a1 1 0 0 1 1-1h5l2 2h9a1 1 0 0 1 1 1v10a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1Z',
  file: 'M7 3h7l5 5v13H7zM14 3v5h5',
  check: 'm5 12 4.5 4.5L19 7',
  arrow: 'M5 12h14m-6-6 6 6-6 6',
  windows: 'M3 5.5 10.5 4.5v7H3zM12 4.2 21 3v8.5h-9zM3 12.5h7.5v7L3 18.5zM12 12.5h9V21l-9-1.2z',
  shield: 'M12 3 4 6v6c0 5 3.5 8 8 9 4.5-1 8-4 8-9V6Z',
  plus: 'M12 5v14M5 12h14',
};

export default function Icon({ name, className = 'h-5 w-5' }: { name: keyof typeof paths | string; className?: string }) {
  return (
    <svg viewBox="0 0 24 24" className={className} fill="none" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round" aria-hidden>
      <path d={paths[name]} />
    </svg>
  );
}
