import React from 'react';
import { AbsoluteFill, Img, interpolate, spring, staticFile, useCurrentFrame, useVideoConfig, Easing } from 'remotion';
import { TransitionSeries, linearTiming } from '@remotion/transitions';
import { fade } from '@remotion/transitions/fade';
import { slide } from '@remotion/transitions/slide';
import { loadFont } from '@remotion/google-fonts/Inter';

// Sortwise explainer (~39 s, 1920x1080, 30 fps). Every caption is on screen, so it works with the sound off.
const { fontFamily } = loadFont('normal', { weights: ['400', '500', '600', '700'], subsets: ['latin'] });

const C = { bg1: '#0b0d12', bg2: '#151a2e', text: '#eef1f7', muted: '#9aa3b5', card: '#161b26', line: 'rgba(255,255,255,0.09)', a: '#6E5BFF', b: '#2FB6FF', green: '#3ddc97' };
const GRAD = `linear-gradient(120deg, ${C.a}, ${C.b})`;
const clamp = { extrapolateLeft: 'clamp', extrapolateRight: 'clamp' } as const;

// ---------------------------------------------------------------- building blocks

const useSpring = (delay = 0, damping = 200) => {
  const frame = useCurrentFrame();
  const { fps } = useVideoConfig();
  return spring({ frame: frame - delay, fps, config: { damping } });
};

const Background: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const frame = useCurrentFrame();
  const drift = Math.sin(frame / 60) * 40;
  return (
    <AbsoluteFill style={{ background: `linear-gradient(150deg, ${C.bg1} 0%, ${C.bg2} 100%)`, fontFamily, color: C.text }}>
      <div style={{ position: 'absolute', width: 900, height: 900, left: 120 + drift, top: -300, borderRadius: '50%', background: 'radial-gradient(circle, rgba(110,91,255,0.22), transparent 65%)' }} />
      <div style={{ position: 'absolute', width: 800, height: 800, right: 80 - drift, top: -200, borderRadius: '50%', background: 'radial-gradient(circle, rgba(47,182,255,0.18), transparent 65%)' }} />
      {children}
    </AbsoluteFill>
  );
};

/** Big caption along the bottom: the message of the scene. */
const Caption: React.FC<{ children: React.ReactNode; delay?: number }> = ({ children, delay = 6 }) => {
  const s = useSpring(delay);
  return (
    <div style={{ position: 'absolute', left: 0, right: 0, bottom: 90, display: 'flex', justifyContent: 'center', opacity: s, transform: `translateY(${(1 - s) * 30}px)` }}>
      <div style={{ fontSize: 54, fontWeight: 600, letterSpacing: -1, textAlign: 'center', maxWidth: 1500, lineHeight: 1.2 }}>{children}</div>
    </div>
  );
};

const Grad: React.FC<{ children: React.ReactNode }> = ({ children }) => (
  <span style={{ background: GRAD, WebkitBackgroundClip: 'text', backgroundClip: 'text', color: 'transparent' }}>{children}</span>
);

const Logo: React.FC<{ size: number }> = ({ size }) => (
  <svg width={size} height={size} viewBox="0 0 100 100">
    <defs><linearGradient id="lg" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stopColor={C.a} /><stop offset="1" stopColor={C.b} /></linearGradient></defs>
    <rect width="100" height="100" rx="24" fill="url(#lg)" />
    <rect x="24" y="25" width="54" height="11" rx="5.5" fill="#fff" />
    <rect x="24" y="44.5" width="40" height="11" rx="5.5" fill="#fff" fillOpacity=".88" />
    <rect x="24" y="64" width="26" height="11" rx="5.5" fill="#fff" fillOpacity=".75" />
  </svg>
);

const FileIcon: React.FC<{ color?: string }> = ({ color = C.muted }) => (
  <svg width="30" height="30" viewBox="0 0 24 24" fill="none" stroke={color} strokeWidth="1.8" strokeLinejoin="round"><path d="M7 3h7l5 5v13H7zM14 3v5h5" /></svg>
);
const FolderIcon: React.FC<{ color?: string; size?: number }> = ({ color = C.b, size = 34 }) => (
  <svg width={size} height={size} viewBox="0 0 24 24" fill="none" stroke={color} strokeWidth="1.8" strokeLinejoin="round"><path d="M3 6a1 1 0 0 1 1-1h5l2 2h9a1 1 0 0 1 1 1v10a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1Z" /></svg>
);

const Chip: React.FC<{ name: string; style?: React.CSSProperties; mono?: boolean }> = ({ name, style, mono = true }) => (
  <div style={{ display: 'flex', alignItems: 'center', gap: 14, padding: '16px 24px', borderRadius: 18, background: C.card, border: `1px solid ${C.line}`, fontSize: 30, fontFamily: mono ? 'Consolas, monospace' : fontFamily, whiteSpace: 'nowrap', boxShadow: '0 20px 40px -20px rgba(0,0,0,0.6)', ...style }}>
    <FileIcon /> {name}
  </div>
);

// ---------------------------------------------------------------- scenes

const MESS = ['IMG_20261129_0001.jpg', 'Copy of invoice (3).pdf', 'setup_x64_final.exe', 'Screenshot 2026-11-28.png', 'holiday.mp4', 'Budget 2026.xlsx',
  'download (7).zip', 'track01.mp3', 'Resume_FINAL_v2.docx', 'IMG_4821.jpg', 'ZoomInstaller.exe', 'notes.txt'];
const MESS_POS = [[180, 150], [1080, 120], [620, 280], [1300, 330], [260, 430], [860, 470], [1420, 560], [140, 640], [700, 650], [1150, 760], [420, 820], [1560, 840]];

const Hook = () => {
  const frame = useCurrentFrame();
  return (
    <Background>
      {MESS.map((n, i) => {
        const s = useSpring(i * 4, 12);
        const wobble = Math.sin((frame + i * 13) / 9) * 6;
        return <Chip key={n} name={n} style={{ position: 'absolute', left: MESS_POS[i][0], top: MESS_POS[i][1] - 40, transform: `scale(${s}) rotate(${(i % 2 ? 1 : -1) * (3 + (i % 3)) + wobble * 0.3}deg)` }} />;
      })}
      <Caption delay={30}>Your Downloads folder, right now.</Caption>
    </Background>
  );
};

const Meet = () => {
  const s = useSpring(0, 14);
  const t = useSpring(12);
  return (
    <Background>
      <AbsoluteFill style={{ alignItems: 'center', justifyContent: 'center', flexDirection: 'column', gap: 40 }}>
        <div style={{ transform: `scale(${s})` }}><Logo size={210} /></div>
        <div style={{ opacity: t, transform: `translateY(${(1 - t) * 30}px)`, textAlign: 'center' }}>
          <div style={{ fontSize: 110, fontWeight: 700, letterSpacing: -3 }}>Meet <Grad>Sortwise</Grad></div>
          <div style={{ fontSize: 44, color: C.muted, marginTop: 14 }}>It files everything for you. Automatically.</div>
        </div>
      </AbsoluteFill>
    </Background>
  );
};

const FOLDERS = [
  { name: 'Documents', files: ['Budget 2026.xlsx', 'invoice-november.pdf'] },
  { name: 'Pictures', files: ['photo_29-11-2026_101532.jpg'] },
  { name: 'Videos', files: ['holiday.mp4'] },
  { name: 'Installers', files: ['ZoomInstaller.exe'] },
];
const FLY = [
  { name: 'Budget 2026.xlsx', to: 0 }, { name: 'IMG_20261129_0001.jpg', to: 1 }, { name: 'holiday.mp4', to: 2 },
  { name: 'ZoomInstaller.exe', to: 3 }, { name: 'invoice-november.pdf', to: 0 },
];

const Sorting = () => {
  const frame = useCurrentFrame();
  const folderX = (i: number) => 1080 + (i % 2) * 400;
  const folderY = (i: number) => 150 + Math.floor(i / 2) * 330;
  return (
    <Background>
      <div style={{ position: 'absolute', left: 140, top: 150, width: 640, height: 640, borderRadius: 32, border: `2px dashed ${C.line}`, display: 'flex', flexDirection: 'column', padding: 36 }}>
        <div style={{ display: 'flex', gap: 14, alignItems: 'center', fontSize: 34, fontWeight: 600, color: C.muted }}><FolderIcon color={C.muted} /> Downloads</div>
      </div>
      {FOLDERS.map((f, i) => {
        const s = useSpring(6 + i * 4);
        const landed = FLY.filter((x, k) => x.to === i && frame > 40 + k * 22 + 20).length;
        return (
          <div key={f.name} style={{ position: 'absolute', left: folderX(i), top: folderY(i), width: 360, height: 280, borderRadius: 28, background: C.card, border: `1px solid ${C.line}`, padding: 30, opacity: s, transform: `scale(${0.9 + s * 0.1})` }}>
            <div style={{ display: 'flex', alignItems: 'center', gap: 14, fontSize: 36, fontWeight: 600 }}><FolderIcon /> {f.name}</div>
            <div style={{ marginTop: 26, fontSize: 64, fontWeight: 700 }}><Grad>{landed}</Grad></div>
            <div style={{ fontSize: 24, color: C.muted }}>{landed === 1 ? 'file' : 'files'} sorted</div>
          </div>
        );
      })}
      {FLY.map((f, k) => {
        const start = 40 + k * 22;
        const p = interpolate(frame, [start, start + 22], [0, 1], { ...clamp, easing: Easing.inOut(Easing.cubic) });
        const x0 = 190, y0 = 250 + k * 95;
        const x1 = folderX(f.to) + 40, y1 = folderY(f.to) + 150;
        const x = x0 + (x1 - x0) * p, y = y0 + (y1 - y0) * p - Math.sin(p * Math.PI) * 120;
        const fadeOut = interpolate(p, [0.85, 1], [1, 0], clamp);
        return <Chip key={f.name} name={f.name} style={{ position: 'absolute', left: x, top: y, transform: `scale(${1 - p * 0.35})`, opacity: fadeOut, fontSize: 26 }} />;
      })}
      <Caption delay={20}>New files go into the right folder the moment they arrive.</Caption>
    </Background>
  );
};

const Renaming = () => {
  const frame = useCurrentFrame();
  const swap = interpolate(frame, [45, 70], [0, 1], clamp);
  const keep = useSpring(80);
  return (
    <Background>
      <AbsoluteFill style={{ alignItems: 'center', justifyContent: 'center', flexDirection: 'column', gap: 50, paddingBottom: 120 }}>
        <div style={{ position: 'relative', height: 100, width: 1100 }}>
          <Chip name="IMG_20261129_0001.jpg" style={{ position: 'absolute', left: '50%', transform: `translateX(-50%) translateY(${-swap * 40}px)`, opacity: 1 - swap, fontSize: 40 }} />
          <Chip name="photo_29-11-2026_101532.jpg" style={{ position: 'absolute', left: '50%', transform: `translateX(-50%) translateY(${(1 - swap) * 40}px)`, opacity: swap, fontSize: 40, border: `2px solid ${C.b}` }} />
        </div>
        <div style={{ opacity: keep, transform: `translateY(${(1 - keep) * 20}px)`, display: 'flex', alignItems: 'center', gap: 22 }}>
          <Chip name="Budget 2026.xlsx" style={{ fontSize: 34 }} />
          <div style={{ fontSize: 34, color: C.green, fontWeight: 600 }}>✓ good name, kept as it is</div>
        </div>
      </AbsoluteFill>
      <Caption delay={10}>Messy names get readable ones, with <Grad>DD-MM-YYYY</Grad> dates.</Caption>
    </Background>
  );
};

const MODES = ['Sort and rename', 'Only sort', 'Only rename'];
const Choose = () => {
  const frame = useCurrentFrame();
  const active = Math.min(2, Math.floor(Math.max(0, frame - 25) / 30));
  return (
    <Background>
      <AbsoluteFill style={{ alignItems: 'center', justifyContent: 'center', gap: 30, flexDirection: 'row', paddingBottom: 120 }}>
        {MODES.map((m, i) => {
          const s = useSpring(i * 6);
          const on = i === active;
          return (
            <div key={m} style={{ opacity: s, transform: `translateY(${(1 - s) * 30}px) scale(${on ? 1.06 : 1})`, padding: '34px 46px', borderRadius: 26, fontSize: 40, fontWeight: 600,
              background: on ? GRAD : C.card, border: `1px solid ${on ? 'transparent' : C.line}`, color: on ? '#fff' : C.muted, boxShadow: on ? '0 24px 60px -20px rgba(79,107,255,0.8)' : 'none' }}>{m}</div>
          );
        })}
      </AbsoluteFill>
      <Caption delay={8}>You decide what changes, folder by folder.</Caption>
    </Background>
  );
};

const Undo = () => {
  const frame = useCurrentFrame();
  const press = interpolate(frame, [55, 62, 70], [1, 0.92, 1], clamp);
  const back = interpolate(frame, [65, 90], [0, 1], { ...clamp, easing: Easing.out(Easing.cubic) });
  const rows = [['photo_29-11-2026_101532.jpg', 'IMG_20261129_0001.jpg'], ['Documents / Budget 2026.xlsx', 'Downloads / Budget 2026.xlsx'], ['Videos / holiday.mp4', 'Downloads / holiday.mp4']];
  return (
    <Background>
      <AbsoluteFill style={{ alignItems: 'center', justifyContent: 'center', paddingBottom: 140 }}>
        <div style={{ width: 1200, borderRadius: 32, background: C.card, border: `1px solid ${C.line}`, padding: 40 }}>
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 26 }}>
            <div style={{ fontSize: 38, fontWeight: 600 }}>Activity</div>
            <div style={{ transform: `scale(${press})`, padding: '16px 30px', borderRadius: 16, background: GRAD, fontSize: 30, fontWeight: 600 }}>↶ Undo last batch</div>
          </div>
          {rows.map(([now, before], i) => (
            <div key={now} style={{ position: 'relative', height: 76, borderTop: `1px solid ${C.line}`, fontSize: 30, fontFamily: 'Consolas, monospace' }}>
              <div style={{ position: 'absolute', top: 20, opacity: 1 - back, transform: `translateX(${back * 40}px)` }}>{now}</div>
              <div style={{ position: 'absolute', top: 20, opacity: back, transform: `translateX(${(back - 1) * 40}px)`, color: C.green }}>{before}</div>
            </div>
          ))}
        </div>
      </AbsoluteFill>
      <Caption delay={8}>Changed your mind? Undo anything, in one click.</Caption>
    </Background>
  );
};

const TOOLS = [
  { shot: 'duplicates.webp', title: 'Duplicate Finder' },
  { shot: 'cleaner.webp', title: 'Storage Cleaner' },
  { shot: 'renamer.webp', title: 'Bulk Renamer' },
  { shot: 'pdf.webp', title: 'PDF Tools' },
];
const ProTools = () => {
  const frame = useCurrentFrame();
  const per = 45;
  const idx = Math.min(TOOLS.length - 1, Math.floor(frame / per));
  return (
    <Background>
      <div style={{ position: 'absolute', top: 70, left: 0, right: 0, textAlign: 'center', fontSize: 44, fontWeight: 600 }}>
        <span style={{ padding: '8px 22px', borderRadius: 999, background: GRAD, fontSize: 28, marginRight: 18, verticalAlign: 'middle' }}>PRO</span>
        {TOOLS[idx].title}
      </div>
      {TOOLS.map((t, i) => {
        const local = frame - i * per;
        const op = interpolate(local, [0, 10, per - 6, per + 4], [0, 1, 1, i === TOOLS.length - 1 ? 1 : 0], clamp);
        const zoom = interpolate(local, [0, per], [1.04, 1], clamp);
        return (
          <Img key={t.shot} src={staticFile(t.shot)} style={{ position: 'absolute', left: 260, top: 160, width: 1400, borderRadius: 20, border: `1px solid ${C.line}`, opacity: op, transform: `scale(${zoom})`, boxShadow: '0 40px 100px -30px rgba(0,0,0,0.8)' }} />
        );
      })}
      <div style={{ position: 'absolute', left: 0, right: 0, bottom: 0, height: 300, background: `linear-gradient(transparent, ${C.bg2} 70%)` }} />
      <Caption delay={4}>Pro adds the tools you’d normally need 3 apps for.</Caption>
    </Background>
  );
};

const Dashboard = () => {
  const frame = useCurrentFrame();
  const zoom = interpolate(frame, [0, 120], [1, 1.06], clamp);
  const s = useSpring(0);
  return (
    <Background>
      <Img src={staticFile('dashboard-dark.webp')} style={{ position: 'absolute', left: 260, top: 80, width: 1400, borderRadius: 20, border: `1px solid ${C.line}`, opacity: s, transform: `scale(${zoom})`, boxShadow: '0 40px 100px -30px rgba(0,0,0,0.8)' }} />
      <div style={{ position: 'absolute', left: 0, right: 0, bottom: 0, height: 340, background: `linear-gradient(transparent, ${C.bg2} 65%)` }} />
      <Caption delay={8}>See how tidy your PC is, at a glance.</Caption>
    </Background>
  );
};

const Cta = () => {
  const s = useSpring(0, 14);
  const t = useSpring(10);
  const u = useSpring(24);
  return (
    <Background>
      <AbsoluteFill style={{ alignItems: 'center', justifyContent: 'center', flexDirection: 'column', gap: 34 }}>
        <div style={{ transform: `scale(${s})` }}><Logo size={150} /></div>
        <div style={{ opacity: t, transform: `translateY(${(1 - t) * 30}px)`, fontSize: 96, fontWeight: 700, letterSpacing: -3, textAlign: 'center' }}>
          Try it <Grad>free for 14 days</Grad>
        </div>
        <div style={{ opacity: u, fontSize: 40, color: C.muted, textAlign: 'center' }}>One-time price · No subscription · Windows 10 &amp; 11</div>
        <div style={{ opacity: u, marginTop: 20, padding: '22px 44px', borderRadius: 20, background: GRAD, fontSize: 44, fontWeight: 600 }}>sortwiseapp.vercel.app</div>
      </AbsoluteFill>
    </Background>
  );
};

// ---------------------------------------------------------------- timeline

const SCENES: [React.FC, number][] = [[Hook, 120], [Meet, 90], [Sorting, 185], [Renaming, 165], [Choose, 130], [Undo, 130], [ProTools, 195], [Dashboard, 120], [Cta, 150]];
const T = 15;
export const EXPLAINER_FRAMES = SCENES.reduce((n, [, d]) => n + d, 0) - T * (SCENES.length - 1);

export const Explainer = () => (
  <TransitionSeries>
    {SCENES.flatMap(([Scene, d], i) => [
      <TransitionSeries.Sequence key={`s${i}`} durationInFrames={d}><Scene /></TransitionSeries.Sequence>,
      ...(i < SCENES.length - 1
        ? [<TransitionSeries.Transition key={`t${i}`} presentation={i % 3 === 1 ? slide({ direction: 'from-right' }) : fade()} timing={linearTiming({ durationInFrames: T })} />]
        : []),
    ])}
  </TransitionSeries>
);
