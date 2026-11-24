import type { ReactNode } from 'react';

export const APP_ICONS = {
  home: (
    <>
      <path d="M4 11.5 12 4l8 7.5" />
      <path d="M6 10.5V20h12v-9.5" />
    </>
  ),
  library: (
    <>
      <line x1={6} y1={5} x2={6} y2={19} />
      <line x1={11} y1={5} x2={11} y2={19} />
      <path d="M15 6.5 19 18" />
      <line x1={4} y1={19} x2={20} y2={19} />
    </>
  ),
  download: (
    <>
      <line x1={12} y1={4} x2={12} y2={15} />
      <polyline points="8 11 12 15 16 11" />
      <path d="M5 19h14" />
    </>
  ),
  upload: (
    <>
      <line x1={12} y1={15} x2={12} y2={4} />
      <polyline points="8 8 12 4 16 8" />
      <path d="M5 19h14" />
    </>
  ),
  settings: (
    <>
      <path d="M4 8h2.6M11.4 8H20" />
      <path d="M4 16h8.6M17.4 16H20" />
      <circle cx={9} cy={8} r={2.4} />
      <circle cx={15} cy={16} r={2.4} />
    </>
  ),
  book: (
    <>
      <path d="M12 6.5C10.3 5.4 7.8 5 5.5 5V18c2.3 0 4.8.4 6.5 1.5" />
      <path d="M12 6.5C13.7 5.4 16.2 5 18.5 5V18c-2.3 0-4.8.4-6.5 1.5" />
      <line x1={12} y1={6.5} x2={12} y2={19.5} />
    </>
  ),
  comic: (
    <>
      <polygon points="12 3.5 20 7.5 12 11.5 4 7.5" />
      <polyline points="4 12 12 16 20 12" />
      <polyline points="4 16.5 12 20.5 20 16.5" />
    </>
  ),
  folder: <path d="M3 7a2 2 0 0 1 2-2h3.5l2 2H19a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z" />,
  trash: (
    <>
      <line x1={4} y1={7} x2={20} y2={7} />
      <path d="M9 7V5a1 1 0 0 1 1-1h4a1 1 0 0 1 1 1v2" />
      <path d="M6.5 7 7.5 19a2 2 0 0 0 2 2h5a2 2 0 0 0 2-2L17.5 7" />
      <line x1={10.5} y1={11} x2={10.5} y2={17} />
      <line x1={13.5} y1={11} x2={13.5} y2={17} />
    </>
  ),
  close: (
    <>
      <line x1={6} y1={6} x2={18} y2={18} />
      <line x1={18} y1={6} x2={6} y2={18} />
    </>
  ),
  retry: (
    <>
      <path d="M19 12a7 7 0 1 1-2.05-4.95" />
      <polyline points="17 3.5 17 7.5 13 7.5" />
    </>
  ),
  check: <polyline points="5 12.5 10 17.5 19 7" />,
  warning: (
    <>
      <path d="M12 4 21 20H3z" />
      <line x1={12} y1={10} x2={12} y2={14.5} />
      <line x1={12} y1={17.5} x2={12.01} y2={17.5} />
    </>
  ),
  plug: (
    <>
      <line x1={9} y1={3} x2={9} y2={7} />
      <line x1={15} y1={3} x2={15} y2={7} />
      <path d="M7 7h10v3a5 5 0 0 1-10 0z" />
      <line x1={12} y1={15} x2={12} y2={21} />
    </>
  ),
  inbox: (
    <>
      <path d="M4 13 6.5 5h11L20 13v5a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2z" />
      <path d="M4 13h4l1.5 2.5h5L16 13h4" />
    </>
  ),
  heart: (
    <path d="M12 7.6C10.8 5.6 8.9 4.4 6.9 4.4 4.2 4.4 2.6 6.6 2.6 9.2 2.6 13.4 7.6 17.4 12 20.5 16.4 17.4 21.4 13.4 21.4 9.2 21.4 6.6 19.8 4.4 17.1 4.4 15.1 4.4 13.2 5.6 12 7.6Z" />
  ),
  'heart-filled': (
    <path
      d="M12 7.6C10.8 5.6 8.9 4.4 6.9 4.4 4.2 4.4 2.6 6.6 2.6 9.2 2.6 13.4 7.6 17.4 12 20.5 16.4 17.4 21.4 13.4 21.4 9.2 21.4 6.6 19.8 4.4 17.1 4.4 15.1 4.4 13.2 5.6 12 7.6Z"
      fill="currentColor"
    />
  ),
  open: (
    <>
      <path d="M14 4h6v6" />
      <path d="M20 4 11 13" />
      <path d="M19 13v5a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V7a2 2 0 0 1 2-2h5" />
    </>
  ),
  chevron: <polyline points="9 5 16 12 9 19" />,
  'chevron-down': <polyline points="5 9 12 16 19 9" />,
  info: (
    <>
      <circle cx={12} cy={12} r={9} />
      <line x1={12} y1={11} x2={12} y2={16.5} />
      <line x1={12} y1={7.5} x2={12.01} y2={7.5} />
    </>
  ),
  cloud: <path d="M7 18a4 4 0 0 1-.5-7.97 5.5 5.5 0 0 1 10.6-1.06A4.25 4.25 0 0 1 17 18z" />,
  sync: (
    <>
      <path d="M4 12a8 8 0 0 1 13.7-5.7L20 8" />
      <polyline points="20 3.5 20 8 15.5 8" />
      <path d="M20 12a8 8 0 0 1-13.7 5.7L4 16" />
      <polyline points="4 20.5 4 16 8.5 16" />
    </>
  ),
  'arrow-right': (
    <>
      <line x1={4} y1={12} x2={19} y2={12} />
      <polyline points="13 6 19 12 13 18" />
    </>
  ),
  'arrow-left': (
    <>
      <line x1={5} y1={12} x2={20} y2={12} />
      <polyline points="11 6 5 12 11 18" />
    </>
  ),
  bookmark: <path d="M7 4h10a1 1 0 0 1 1 1v15l-6-4-6 4V5a1 1 0 0 1 1-1z" />,
  copy: (
    <>
      <path d="M9 9h9a1 1 0 0 1 1 1v9a1 1 0 0 1-1 1H9a1 1 0 0 1-1-1v-9a1 1 0 0 1 1-1z" />
      <path d="M6 15H5a1 1 0 0 1-1-1V5a1 1 0 0 1 1-1h9a1 1 0 0 1 1 1v1" />
    </>
  ),
  share: (
    <>
      <circle cx={17} cy={6} r={2.4} />
      <circle cx={7} cy={12} r={2.4} />
      <circle cx={17} cy={18} r={2.4} />
      <line x1={9.1} y1={10.9} x2={14.9} y2={7.1} />
      <line x1={9.1} y1={13.1} x2={14.9} y2={16.9} />
    </>
  ),
  edit: (
    <>
      <path d="M4 20h4L18.5 9.5a2 2 0 0 0-2.8-2.8L5 17.2z" />
      <line x1={14} y1={7.5} x2={17} y2={10.5} />
    </>
  ),
  notes: (
    <>
      <line x1={5} y1={7} x2={19} y2={7} />
      <line x1={5} y1={12} x2={19} y2={12} />
      <line x1={5} y1={17} x2={13} y2={17} />
    </>
  ),
  eye: (
    <>
      <path d="M1.9 12S5.5 5.5 12 5.5 22.1 12 22.1 12 18.5 18.5 12 18.5 1.9 12 1.9 12z" />
      <circle cx={12} cy={12} r={3} />
    </>
  ),
  'eye-off': (
    <>
      <path d="M9.9 5.8A9.6 9.6 0 0 1 12 5.5c6.5 0 10.1 6.5 10.1 6.5a17 17 0 0 1-3.2 4.05M6.3 7.9A17 17 0 0 0 1.9 12S5.5 18.5 12 18.5a9.4 9.4 0 0 0 3.9-.82" />
      <path d="M9.9 9.9a3 3 0 0 0 4.2 4.2" />
      <line x1={3.5} y1={3.5} x2={20.5} y2={20.5} />
    </>
  ),
  globe: (
    <>
      <circle cx={12} cy={12} r={9} />
      <line x1={3} y1={12} x2={21} y2={12} />
      <path d="M12 3a14 14 0 0 1 0 18a14 14 0 0 1 0-18z" />
    </>
  ),
  ereader: (
    <>
      <rect x={4} y={2.5} width={16} height={19} rx={2} />
      <line x1={7.5} y1={7} x2={16.5} y2={7} />
      <line x1={7.5} y1={10.5} x2={16.5} y2={10.5} />
      <line x1={7.5} y1={14} x2={13} y2={14} />
      <line x1={9.5} y1={18.5} x2={14.5} y2={18.5} />
    </>
  ),
  search: (
    <>
      <circle cx={10.5} cy={10.5} r={6} />
      <line x1={15} y1={15} x2={20} y2={20} />
    </>
  ),
  grid: (
    <>
      <rect x={4} y={4} width={7} height={7} rx={1.5} />
      <rect x={13} y={4} width={7} height={7} rx={1.5} />
      <rect x={4} y={13} width={7} height={7} rx={1.5} />
      <rect x={13} y={13} width={7} height={7} rx={1.5} />
    </>
  ),
  headphones: (
    <>
      <path d="M4 15v-3a8 8 0 0 1 16 0v3" />
      <rect x={3.5} y={14} width={4.5} height={6.5} rx={1.6} />
      <rect x={16} y={14} width={4.5} height={6.5} rx={1.6} />
    </>
  ),
  list: (
    <>
      <line x1={9} y1={6.5} x2={20} y2={6.5} />
      <line x1={9} y1={12} x2={20} y2={12} />
      <line x1={9} y1={17.5} x2={20} y2={17.5} />
      <circle cx={4.8} cy={6.5} r={0.9} fill="currentColor" />
      <circle cx={4.8} cy={12} r={0.9} fill="currentColor" />
      <circle cx={4.8} cy={17.5} r={0.9} fill="currentColor" />
    </>
  ),
  timer: (
    <>
      <circle cx={12} cy={13} r={7.5} />
      <polyline points="12 9 12 13 14.8 14.8" />
      <line x1={9.5} y1={3} x2={14.5} y2={3} />
    </>
  ),
  contrast: (
    <>
      <circle cx={12} cy={12} r={9} />
      <path d="M12 3a9 9 0 0 0 0 18z" fill="currentColor" />
    </>
  ),
} satisfies Record<string, ReactNode>;
