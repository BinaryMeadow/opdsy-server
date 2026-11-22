import type { ReactNode } from 'react';

const INK = '#1f2937';

function Eyes({ y = 34, gap = 7, r = 2.4 }: { y?: number; gap?: number; r?: number }): ReactNode {
  return (
    <>
      <circle cx={32 - gap} cy={y} r={r} fill={INK} />
      <circle cx={32 + gap} cy={y} r={r} fill={INK} />
    </>
  );
}

export const AVATAR_ART = {
  cat: (
    <>
      <rect width={64} height={64} fill="#fde68a" />
      <path d="M15 30 L17 11 L31 21 Z M49 30 L47 11 L33 21 Z" fill="#f59e0b" />
      <path d="M18 24 L19 15 L26 20 Z M46 24 L45 15 L38 20 Z" fill="#fbcfe8" />
      <circle cx={32} cy={37} r={18} fill="#f59e0b" />
      <Eyes y={34} />
      <path d="M29.5 40 L34.5 40 L32 43 Z" fill="#db2777" />
      <path
        d="M14 40 L24 42 M14 45 L24 44 M50 40 L40 42 M50 45 L40 44"
        stroke={INK}
        strokeWidth={1}
        strokeLinecap="round"
      />
    </>
  ),
  fox: (
    <>
      <rect width={64} height={64} fill="#fed7aa" />
      <path d="M14 30 L16 10 L30 21 Z M50 30 L48 10 L34 21 Z" fill="#ea580c" />
      <path d="M17 24 L18 15 L25 20 Z M47 24 L46 15 L39 20 Z" fill={INK} />
      <path d="M12 29 Q14 18 32 19 Q50 18 52 29 Q50 42 32 53 Q14 42 12 29 Z" fill="#ea580c" />
      <path d="M17 35 Q26 38 32 37 Q38 38 47 35 Q42 45 32 53 Q22 45 17 35 Z" fill="#fff7ed" />
      <Eyes y={31} gap={8} />
      <circle cx={32} cy={50} r={2.6} fill={INK} />
    </>
  ),
  owl: (
    <>
      <rect width={64} height={64} fill="#c7d2fe" />
      <path d="M15 22 L18 10 L26 18 Z M49 22 L46 10 L38 18 Z" fill="#92400e" />
      <ellipse cx={32} cy={38} rx={19} ry={21} fill="#92400e" />
      <ellipse cx={32} cy={50} rx={11} ry={8} fill="#d6a36a" />
      <circle cx={24.5} cy={31} r={7.5} fill="#fff" />
      <circle cx={39.5} cy={31} r={7.5} fill="#fff" />
      <circle cx={24.5} cy={31} r={3.6} fill={INK} />
      <circle cx={39.5} cy={31} r={3.6} fill={INK} />
      <path d="M29.5 38 L34.5 38 L32 43.5 Z" fill="#f59e0b" />
    </>
  ),
  bear: (
    <>
      <rect width={64} height={64} fill="#bbf7d0" />
      <circle cx={18} cy={21} r={7} fill="#92400e" />
      <circle cx={46} cy={21} r={7} fill="#92400e" />
      <circle cx={18} cy={21} r={3.5} fill="#d97706" />
      <circle cx={46} cy={21} r={3.5} fill="#d97706" />
      <circle cx={32} cy={36} r={19} fill="#92400e" />
      <ellipse cx={32} cy={43} rx={9} ry={7} fill="#fcd9a8" />
      <ellipse cx={32} cy={40} rx={3.4} ry={2.4} fill={INK} />
      <Eyes y={32} gap={8} />
    </>
  ),
  panda: (
    <>
      <rect width={64} height={64} fill="#e9d5ff" />
      <circle cx={17} cy={20} r={7} fill={INK} />
      <circle cx={47} cy={20} r={7} fill={INK} />
      <circle cx={32} cy={36} r={19} fill="#ffffff" />
      <ellipse cx={24} cy={34} rx={4.8} ry={6.5} fill={INK} transform="rotate(30 24 34)" />
      <ellipse cx={40} cy={34} rx={4.8} ry={6.5} fill={INK} transform="rotate(-30 40 34)" />
      <circle cx={24.5} cy={33} r={1.8} fill="#fff" />
      <circle cx={39.5} cy={33} r={1.8} fill="#fff" />
      <ellipse cx={32} cy={42} rx={3.2} ry={2.2} fill={INK} />
    </>
  ),
  rabbit: (
    <>
      <rect width={64} height={64} fill="#fbcfe8" />
      <ellipse cx={24} cy={17} rx={5.5} ry={14} fill="#f3f4f6" />
      <ellipse cx={40} cy={17} rx={5.5} ry={14} fill="#f3f4f6" />
      <ellipse cx={24} cy={17} rx={2.6} ry={10} fill="#f9a8d4" />
      <ellipse cx={40} cy={17} rx={2.6} ry={10} fill="#f9a8d4" />
      <circle cx={32} cy={41} r={17} fill="#f3f4f6" />
      <Eyes y={38} />
      <path d="M29.5 44 L34.5 44 L32 46.5 Z" fill="#ec4899" />
      <circle cx={21} cy={45} r={3} fill="#fbcfe8" />
      <circle cx={43} cy={45} r={3} fill="#fbcfe8" />
    </>
  ),
  frog: (
    <>
      <rect width={64} height={64} fill="#bae6fd" />
      <circle cx={21} cy={26} r={8} fill="#22c55e" />
      <circle cx={43} cy={26} r={8} fill="#22c55e" />
      <ellipse cx={32} cy={41} rx={21} ry={15} fill="#22c55e" />
      <circle cx={21} cy={26} r={5} fill="#fff" />
      <circle cx={43} cy={26} r={5} fill="#fff" />
      <circle cx={21} cy={26} r={2.4} fill={INK} />
      <circle cx={43} cy={26} r={2.4} fill={INK} />
      <path
        d="M22 44 Q32 51 42 44"
        fill="none"
        stroke={INK}
        strokeWidth={2}
        strokeLinecap="round"
      />
      <circle cx={17} cy={41} r={3} fill="#f9a8d4" />
      <circle cx={47} cy={41} r={3} fill="#f9a8d4" />
    </>
  ),
  penguin: (
    <>
      <rect width={64} height={64} fill="#a5f3fc" />
      <circle cx={32} cy={36} r={21} fill={INK} />
      <circle cx={26} cy={38} r={9.5} fill="#fff" />
      <circle cx={38} cy={38} r={9.5} fill="#fff" />
      <Eyes y={36} gap={6} r={2.2} />
      <path d="M28 42 L36 42 L32 47.5 Z" fill="#f59e0b" />
    </>
  ),
  lion: (
    <>
      <rect width={64} height={64} fill="#fef3c7" />
      <circle cx={32} cy={35} r={24} fill="#b45309" />
      <circle cx={21} cy={22} r={4.5} fill="#fbbf24" />
      <circle cx={43} cy={22} r={4.5} fill="#fbbf24" />
      <circle cx={32} cy={36} r={16} fill="#fbbf24" />
      <ellipse cx={32} cy={43} rx={7.5} ry={5.5} fill="#fde68a" />
      <Eyes y={33} gap={6.5} />
      <path d="M29 39.5 L35 39.5 L32 43 Z" fill="#78350f" />
    </>
  ),
  koala: (
    <>
      <rect width={64} height={64} fill="#d1fae5" />
      <circle cx={14} cy={27} r={10} fill="#9ca3af" />
      <circle cx={50} cy={27} r={10} fill="#9ca3af" />
      <circle cx={14} cy={27} r={5.5} fill="#f3f4f6" />
      <circle cx={50} cy={27} r={5.5} fill="#f3f4f6" />
      <circle cx={32} cy={37} r={18} fill="#9ca3af" />
      <ellipse cx={32} cy={41} rx={5} ry={7} fill="#374151" />
      <Eyes y={33} gap={9} />
    </>
  ),
  mouse: (
    <>
      <rect width={64} height={64} fill="#fecaca" />
      <circle cx={17} cy={21} r={11} fill="#a8a29e" />
      <circle cx={47} cy={21} r={11} fill="#a8a29e" />
      <circle cx={17} cy={21} r={6.5} fill="#f9a8d4" />
      <circle cx={47} cy={21} r={6.5} fill="#f9a8d4" />
      <circle cx={32} cy={39} r={16} fill="#a8a29e" />
      <Eyes y={36} gap={6} />
      <circle cx={32} cy={44} r={2.6} fill="#ec4899" />
      <path
        d="M16 43 L26 44 M16 48 L26 46 M48 43 L38 44 M48 48 L38 46"
        stroke={INK}
        strokeWidth={1}
        strokeLinecap="round"
      />
    </>
  ),
  whale: (
    <>
      <rect width={64} height={64} fill="#dbeafe" />
      <path
        d="M30 19 Q30 12 25 10 M30 19 Q30 12 35 10"
        fill="none"
        stroke="#3b82f6"
        strokeWidth={2}
        strokeLinecap="round"
      />
      <path
        d="M8 38 Q8 22 30 22 Q48 22 50 36 L57 29 Q59 38 55 43 Q50 53 30 53 Q8 53 8 38 Z"
        fill="#3b82f6"
      />
      <path d="M10 42 Q20 51 34 50 Q46 49 50 42 Q30 46 10 42 Z" fill="#bfdbfe" />
      <circle cx={21} cy={35} r={2.4} fill={INK} />
      <path
        d="M24 41 Q28 43 32 41"
        fill="none"
        stroke={INK}
        strokeWidth={1.6}
        strokeLinecap="round"
      />
    </>
  ),
} satisfies Record<string, ReactNode>;

export type AvatarId = keyof typeof AVATAR_ART;

export const AVATAR_IDS = Object.keys(AVATAR_ART) as AvatarId[];

export function isAvatarId(value: string | null | undefined): value is AvatarId {
  return value !== null && value !== undefined && Object.hasOwn(AVATAR_ART, value);
}
