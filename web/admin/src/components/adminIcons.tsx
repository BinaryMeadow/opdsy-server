import type { ReactNode } from 'react';

export const ADMIN_ICONS = {
  plus: (
    <>
      <line x1={12} y1={5} x2={12} y2={19} />
      <line x1={5} y1={12} x2={19} y2={12} />
    </>
  ),
  menu: (
    <>
      <line x1={4} y1={7} x2={20} y2={7} />
      <line x1={4} y1={12} x2={20} y2={12} />
      <line x1={4} y1={17} x2={20} y2={17} />
    </>
  ),
  user: (
    <>
      <circle cx={12} cy={8.5} r={3.8} />
      <path d="M4.5 20a7.5 7.5 0 0 1 15 0" />
    </>
  ),
  users: (
    <>
      <circle cx={9} cy={8.5} r={3.5} />
      <path d="M2.5 19.5a6.5 6.5 0 0 1 13 0" />
      <path d="M15.5 5.2a3.5 3.5 0 0 1 0 6.6" />
      <path d="M18 14a6.5 6.5 0 0 1 3.5 5.5" />
    </>
  ),
  'user-plus': (
    <>
      <circle cx={10} cy={8.5} r={3.8} />
      <path d="M2.5 20a7.5 7.5 0 0 1 12.6-5.5" />
      <line x1={18.5} y1={14} x2={18.5} y2={20} />
      <line x1={15.5} y1={17} x2={21.5} y2={17} />
    </>
  ),
  shield: (
    <>
      <path d="M12 3.5 19 6v5.5c0 4.3-2.9 7.6-7 9-4.1-1.4-7-4.7-7-9V6z" />
      <polyline points="9 12 11.2 14.2 15.2 10" />
    </>
  ),
  key: (
    <>
      <circle cx={8} cy={15} r={4} />
      <path d="M10.8 12.2 19 4" />
      <path d="M16 7l2.5 2.5" />
      <path d="M13.5 9.5 15.5 11.5" />
    </>
  ),
  lock: (
    <>
      <rect x={5} y={10.5} width={14} height={10} rx={2.5} />
      <path d="M8 10.5V8a4 4 0 0 1 8 0v2.5" />
      <line x1={12} y1={14.5} x2={12} y2={16.5} />
    </>
  ),
  'sign-out': (
    <>
      <path d="M14 4h3a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2h-3" />
      <line x1={4} y1={12} x2={14.5} y2={12} />
      <polyline points="8 8 4 12 8 16" />
    </>
  ),
  server: (
    <>
      <rect x={4} y={4} width={16} height={7} rx={2} />
      <rect x={4} y={13} width={16} height={7} rx={2} />
      <line x1={8} y1={7.5} x2={8.01} y2={7.5} />
      <line x1={8} y1={16.5} x2={8.01} y2={16.5} />
      <line x1={12} y1={7.5} x2={16} y2={7.5} />
      <line x1={12} y1={16.5} x2={16} y2={16.5} />
    </>
  ),
  pulse: <polyline points="3 12.5 7.5 12.5 10 6 14 18.5 16.5 12.5 21 12.5" />,
  logs: (
    <>
      <path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8z" />
      <path d="M14 3v5h5" />
      <line x1={8.5} y1={12.5} x2={15.5} y2={12.5} />
      <line x1={8.5} y1={16} x2={13} y2={16} />
    </>
  ),
  radar: (
    <>
      <path d="M19.5 9a8 8 0 1 1-4-4.5" />
      <path d="M15.7 11a4 4 0 1 1-2.7-2.9" />
      <line x1={12} y1={12} x2={19} y2={5} />
      <circle cx={12} cy={12} r={0.9} fill="currentColor" />
    </>
  ),
  database: (
    <>
      <ellipse cx={12} cy={6} rx={7} ry={2.8} />
      <path d="M5 6v6c0 1.5 3.1 2.8 7 2.8s7-1.3 7-2.8V6" />
      <path d="M5 12v6c0 1.5 3.1 2.8 7 2.8s7-1.3 7-2.8v-6" />
    </>
  ),
  organisation: (
    <>
      <rect x={9} y={3.5} width={6} height={5} rx={1.4} />
      <rect x={3.5} y={15.5} width={6} height={5} rx={1.4} />
      <rect x={14.5} y={15.5} width={6} height={5} rx={1.4} />
      <path d="M12 8.5v3.5" />
      <path d="M6.5 15.5V13a1 1 0 0 1 1-1h9a1 1 0 0 1 1 1v2.5" />
    </>
  ),
  publications: (
    <>
      <rect x={4} y={4} width={4.5} height={16} rx={1} />
      <rect x={10} y={4} width={4.5} height={16} rx={1} />
      <path d="m16 5.2 3.4-.9 2.6 14.9-3.4.9z" />
      <line x1={4} y1={8} x2={8.5} y2={8} />
      <line x1={10} y1={8} x2={14.5} y2={8} />
    </>
  ),
  collection: (
    <>
      <rect x={4} y={9} width={16} height={11} rx={2} />
      <path d="M6 6h12" />
      <path d="M8 3h8" />
    </>
  ),
  duplicate: (
    <>
      <rect x={8} y={8} width={12} height={12} rx={2} />
      <path d="M16 8V6a2 2 0 0 0-2-2H6a2 2 0 0 0-2 2v8a2 2 0 0 0 2 2h2" />
      <line x1={14} y1={11} x2={14} y2={17} />
      <line x1={11} y1={14} x2={17} y2={14} />
    </>
  ),
  sun: (
    <>
      <circle cx={12} cy={12} r={4} />
      <path d="M12 2.5v2M12 19.5v2M4.6 4.6l1.4 1.4M18 18l1.4 1.4M2.5 12h2M19.5 12h2M4.6 19.4 6 18M18 6l1.4-1.4" />
    </>
  ),
  moon: <path d="M20 14.5A8 8 0 0 1 9.5 4a8 8 0 1 0 10.5 10.5z" />,
  palette: (
    <>
      <path d="M12 3.5a8.5 8.5 0 0 0 0 17c1.2 0 1.8-.8 1.8-1.7 0-1.2-1-1.6-1-2.7 0-1 .8-1.6 1.8-1.6H17a3.5 3.5 0 0 0 3.5-3.5c0-4.2-3.8-7.5-8.5-7.5z" />
      <circle cx={7.8} cy={11} r={1} fill="currentColor" />
      <circle cx={10.5} cy={7.5} r={1} fill="currentColor" />
      <circle cx={15} cy={7.8} r={1} fill="currentColor" />
    </>
  ),
  bell: (
    <>
      <path d="M6 16.5V11a6 6 0 0 1 12 0v5.5l1.5 1.5h-15z" />
      <path d="M10 20.5a2.2 2.2 0 0 0 4 0" />
    </>
  ),
  link: (
    <>
      <path d="M10 14a4 4 0 0 0 5.7 0l3-3a4 4 0 0 0-5.7-5.7l-1 1" />
      <path d="M14 10a4 4 0 0 0-5.7 0l-3 3a4 4 0 0 0 5.7 5.7l1-1" />
    </>
  ),
  activity: (
    <>
      <circle cx={12} cy={12} r={9} />
      <polyline points="12 7 12 12 15.5 14" />
    </>
  ),
  disk: (
    <>
      <rect x={3.5} y={6} width={17} height={12} rx={2.5} />
      <line x1={3.5} y1={13.5} x2={20.5} y2={13.5} />
      <line x1={16.5} y1={16} x2={16.51} y2={16} />
    </>
  ),
  image: (
    <>
      <rect x={4} y={4} width={16} height={16} rx={2.5} />
      <circle cx={9} cy={9.5} r={1.6} />
      <path d="m4.5 17.5 4.5-4.5 3.5 3.5 2.5-2.5 4.5 4.5" />
    </>
  ),
  tag: (
    <>
      <path d="M3.5 12V5a1.5 1.5 0 0 1 1.5-1.5h7l8.5 8.5-8.5 8.5z" />
      <circle cx={8.5} cy={8.5} r={1.3} />
    </>
  ),
  sparkle: (
    <>
      <path d="M12 3.5c.6 4.2 2.3 6 6.5 6.5-4.2.6-5.9 2.3-6.5 6.5-.6-4.2-2.3-5.9-6.5-6.5 4.2-.5 5.9-2.3 6.5-6.5z" />
      <path d="M18.5 15.5c.3 1.9 1 2.7 3 3-2 .3-2.7 1-3 3-.3-2-1-2.7-3-3 2-.3 2.7-1.1 3-3z" />
    </>
  ),
  'sort-ascending': (
    <>
      <line x1={7} y1={19} x2={7} y2={5} />
      <polyline points="4 8 7 5 10 8" />
      <line x1={13} y1={7} x2={20} y2={7} />
      <line x1={13} y1={12} x2={18} y2={12} />
      <line x1={13} y1={17} x2={16} y2={17} />
    </>
  ),
  'sort-descending': (
    <>
      <line x1={7} y1={5} x2={7} y2={19} />
      <polyline points="4 16 7 19 10 16" />
      <line x1={13} y1={7} x2={16} y2={7} />
      <line x1={13} y1={12} x2={18} y2={12} />
      <line x1={13} y1={17} x2={20} y2={17} />
    </>
  ),
  filter: (
    <>
      <path d="M4 5.5h16l-6.2 7.2v5.6l-3.6 1.7v-7.3z" />
    </>
  ),
  play: <path d="M8 5.5v13l10.5-6.5z" />,
  pause: (
    <>
      <rect x={6.5} y={5} width={3.5} height={14} rx={1.2} />
      <rect x={14} y={5} width={3.5} height={14} rx={1.2} />
    </>
  ),
  'track-previous': (
    <>
      <line x1={6} y1={5.5} x2={6} y2={18.5} />
      <path d="M18 5.5v13L8.5 12z" />
    </>
  ),
  'track-next': (
    <>
      <line x1={18} y1={5.5} x2={18} y2={18.5} />
      <path d="M6 5.5v13l9.5-6.5z" />
    </>
  ),
  'skip-back': (
    <>
      <path d="M4.5 12a7.5 7.5 0 1 0 2.2-5.3" />
      <polyline points="4.5 4 4.5 8 8.5 8" />
      <path d="M10 10.5h2.5v5" />
    </>
  ),
  'skip-forward': (
    <>
      <path d="M19.5 12a7.5 7.5 0 1 1-2.2-5.3" />
      <polyline points="19.5 4 19.5 8 15.5 8" />
      <path d="M10 10.5h2.5v5" />
    </>
  ),
  'one-page': <rect x={7} y={4} width={10} height={16} rx={1.5} />,
  'two-page': (
    <>
      <rect x={3.5} y={5} width={8.5} height={14} rx={1.5} />
      <rect x={12} y={5} width={8.5} height={14} rx={1.5} />
    </>
  ),
  'fit-width': (
    <>
      <line x1={4} y1={12} x2={20} y2={12} />
      <polyline points="7 9 4 12 7 15" />
      <polyline points="17 9 20 12 17 15" />
      <line x1={4} y1={4} x2={4} y2={20} />
      <line x1={20} y1={4} x2={20} y2={20} />
    </>
  ),
  'fit-height': (
    <>
      <line x1={12} y1={4} x2={12} y2={20} />
      <polyline points="9 7 12 4 15 7" />
      <polyline points="9 17 12 20 15 17" />
      <line x1={4} y1={4} x2={20} y2={4} />
      <line x1={4} y1={20} x2={20} y2={20} />
    </>
  ),
  'text-size': (
    <>
      <polyline points="3.5 18 8 6 12.5 18" />
      <line x1={5.2} y1={14} x2={10.8} y2={14} />
      <polyline points="13.5 18 17 10 20.5 18" />
      <line x1={14.8} y1={15.5} x2={19.2} y2={15.5} />
    </>
  ),
  drag: (
    <>
      <circle cx={9} cy={7} r={0.9} />
      <circle cx={15} cy={7} r={0.9} />
      <circle cx={9} cy={12} r={0.9} />
      <circle cx={15} cy={12} r={0.9} />
      <circle cx={9} cy={17} r={0.9} />
      <circle cx={15} cy={17} r={0.9} />
    </>
  ),
} satisfies Record<string, ReactNode>;
