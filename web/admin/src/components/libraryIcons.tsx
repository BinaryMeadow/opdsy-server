export const LIBRARY_ICONS = {
  'kind-mixed': (
    <>
      <rect x={4} y={4} width={7} height={7} rx={1.5} />
      <circle cx={16.5} cy={7.5} r={3.5} />
      <path d="M7.5 13.5 11 20H4z" />
      <rect x={13} y={13} width={7} height={7} rx={1.5} />
    </>
  ),
  'kind-books': (
    <>
      <path d="M6 18.5V5.5A1.5 1.5 0 0 1 7.5 4h11v13h-11A1.5 1.5 0 0 0 6 18.5 1.5 1.5 0 0 0 7.5 20h11" />
      <path d="M10.5 4v6l2-1.5 2 1.5V4" />
    </>
  ),
  'kind-comics': (
    <>
      <rect x={3.5} y={4} width={17} height={16} rx={2} />
      <line x1={11} y1={4} x2={11} y2={12} />
      <line x1={3.5} y1={12} x2={20.5} y2={12} />
      <line x1={14.5} y1={12} x2={12.5} y2={20} />
    </>
  ),
  'kind-audiobooks': (
    <>
      <path d="M4.5 14v-2a7.5 7.5 0 0 1 15 0v2" />
      <rect x={3.5} y={13} width={3.5} height={6} rx={1.4} />
      <rect x={17} y={13} width={3.5} height={6} rx={1.4} />
      <line x1={10} y1={14.5} x2={10} y2={17.5} />
      <line x1={12} y1={12.5} x2={12} y2={19.5} />
      <line x1={14} y1={14.5} x2={14} y2={17.5} />
    </>
  ),
  'kind-pdfs': (
    <>
      <path d="M14 3.5H7A1.5 1.5 0 0 0 5.5 5v14A1.5 1.5 0 0 0 7 20.5h10a1.5 1.5 0 0 0 1.5-1.5V8z" />
      <path d="M14 3.5V8h4.5" />
      <line x1={8.5} y1={12} x2={15.5} y2={12} />
      <line x1={8.5} y1={15} x2={15.5} y2={15} />
      <line x1={8.5} y1={18} x2={12.5} y2={18} />
    </>
  ),
  speaker: (
    <>
      <path d="M4 9.5h3.5L12 5.5v13l-4.5-4H4z" />
      <path d="M15.5 9a4 4 0 0 1 0 6" />
      <path d="M18 6.5a7.5 7.5 0 0 1 0 11" />
    </>
  ),
  stop: <rect x={6.5} y={6.5} width={11} height={11} rx={1.5} />,
  dictionary: (
    <>
      <path d="M5 18.5V5.5A1.5 1.5 0 0 1 6.5 4H19v13H6.5A1.5 1.5 0 0 0 5 18.5 1.5 1.5 0 0 0 6.5 20H19" />
      <path d="M9.5 13.5 12 7l2.5 6.5" />
      <line x1={10.3} y1={11.5} x2={13.7} y2={11.5} />
    </>
  ),
};
