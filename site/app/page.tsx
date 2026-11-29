import { Header, Footer } from './components/Chrome';
import Icon from './components/Icon';
import { site } from './site';

const features = [
  { icon: 'bolt', title: 'Sorts as files arrive', text: 'New downloads go straight into Documents, Pictures, Videos, Music or Installers. You never touch a thing.' },
  { icon: 'tag', title: 'Fixes messy names', text: 'IMG_20261129_0001.jpg becomes photo_29-11-2026_101532.jpg. Names that already make sense are left exactly as they are.' },
  { icon: 'sliders', title: 'You decide what changes', text: 'Per folder: sort and rename, only sort, or only rename. Sortwise makes only the change you picked.' },
  { icon: 'undo', title: 'Undo anything', text: 'Every move and rename is logged. One click puts a whole batch back where it was.' },
  { icon: 'wand', title: 'Rules, if you want them', text: 'Ready-made recipes, or your own rules by name, type, size or age. Preview the result before anything moves.' },
  { icon: 'lock', title: 'Private by design', text: 'Your files never leave your PC. No account and no tracking. It only goes online to check your licence.' },
];

const pro = [
  { icon: 'copy', title: 'Duplicate Finder', text: 'Finds exact copies and look-alike photos, keeps the best one and sends the rest to the Recycle Bin.' },
  { icon: 'broom', title: 'Storage Cleaner', text: 'Clears temp files, old installers, Windows Update leftovers and crash dumps, with one permission prompt.' },
  { icon: 'rename', title: 'Bulk Renamer', text: 'Rename hundreds of files with patterns, numbering, dates and find and replace. Live preview, full undo.' },
  { icon: 'image', title: 'Image Tools', text: 'Convert between JPG, PNG, WebP, GIF, BMP and TIFF, and resize a whole folder in one go.' },
  { icon: 'pdf', title: 'PDF Tools', text: 'Merge PDFs, or turn scans and photos into one PDF in the order you choose.' },
  { icon: 'tray', title: 'Drop Shelf', text: 'A floating shelf (Ctrl+Alt+D) to collect files from anywhere, then move or copy them together.' },
];

const steps = [
  { n: '1', title: 'Install', text: 'A two-minute install. Sortwise starts with a smart default you can change any time.' },
  { n: '2', title: 'Pick your folders', text: 'Downloads and Desktop to start, or your whole PC in one click.' },
  { n: '3', title: 'Forget about it', text: 'It works quietly in the tray. Check the dashboard when you’re curious.' },
];

const demo = [
  { from: 'IMG_20261129_0001.jpg', folder: 'Pictures', to: 'photo_29-11-2026_101532.jpg' },
  { from: 'Budget 2026.xlsx', folder: 'Documents', to: 'Budget 2026.xlsx' },
  { from: 'ZoomInstaller.exe', folder: 'Installers', to: 'ZoomInstaller.exe' },
  { from: 'invoice-november.pdf', folder: 'Documents', to: 'invoice-november.pdf' },
  { from: 'holiday.mp4', folder: 'Videos', to: 'holiday.mp4' },
];

const faqs = [
  { q: 'Will Sortwise mess up my files?', a: 'No. It never touches Windows or program folders. You can preview before organizing, every change can be undone, and anything removed goes to the Recycle Bin.' },
  { q: 'Does it upload my files anywhere?', a: 'Never. Sorting and renaming happen entirely on your PC. The only thing that goes online is a licence check every few days, and it still works offline for up to 45 days.' },
  { q: 'Is this a subscription?', a: `No. You pay once and keep it. Every licence works on ${site.pcsPerKey} PCs, and you can move it to a new PC whenever you like.` },
  { q: 'What’s the difference between Basic and Pro?', a: 'Basic is the full automatic organizer: sorting, smart renaming, rules and undo. Pro adds the six power tools: Duplicate Finder, Storage Cleaner, Bulk Renamer, Image Tools, PDF Tools and Drop Shelf.' },
  { q: 'Why does Windows show “Windows protected your PC”?', a: 'Sortwise is a new app from an independent developer and isn’t code-signed yet, so Windows asks before running it. Click “More info”, then “Run anyway”.' },
  { q: 'Which Windows versions are supported?', a: 'Windows 10 (version 1607 or later) and Windows 11, 64-bit.' },
  { q: 'What if it’s not for me?', a: `Try every feature free for ${site.trialDays} days, no card needed. If you buy and change your mind, you get a full refund within ${site.refundDays} days.` },
];

function jsonLd() {
  const data = [
    {
      '@context': 'https://schema.org', '@type': 'SoftwareApplication', name: site.name, description: site.description,
      applicationCategory: 'UtilitiesApplication', operatingSystem: 'Windows 10, Windows 11', softwareVersion: site.version, url: site.url,
      offers: [
        { '@type': 'Offer', name: 'Sortwise Basic', price: site.prices.basic, priceCurrency: site.prices.currency },
        { '@type': 'Offer', name: 'Sortwise Pro', price: site.prices.pro, priceCurrency: site.prices.currency },
      ],
    },
    {
      '@context': 'https://schema.org', '@type': 'VideoObject', name: 'Sortwise in 40 seconds',
      description: 'How Sortwise sorts new files into folders, renames messy names with DD-MM-YYYY dates and lets you undo anything.',
      thumbnailUrl: `${site.url}/video/poster.webp`, contentUrl: `${site.url}/video/sortwise-explainer.mp4`,
      uploadDate: '2026-11-30', duration: 'PT39S',
    },
    {
      '@context': 'https://schema.org', '@type': 'FAQPage',
      mainEntity: faqs.map((f) => ({ '@type': 'Question', name: f.q, acceptedAnswer: { '@type': 'Answer', text: f.a } })),
    },
  ];
  // Escape "<" so the JSON can never close the script tag.
  return JSON.stringify(data).replace(/</g, '\\u003c');
}

const delay = (ms: number) => ({ '--d': `${ms}ms` }) as React.CSSProperties;

function Section({ id, eyebrow, title, sub, children }: { id?: string; eyebrow: string; title: React.ReactNode; sub?: string; children: React.ReactNode }) {
  return (
    <section id={id} className="mx-auto max-w-6xl px-5 py-24 sm:py-28">
      <div className="mx-auto max-w-2xl text-center" data-reveal>
        <p className="text-sm font-semibold tracking-wide text-accent">{eyebrow}</p>
        <h2 className="mt-3 text-3xl font-semibold tracking-tight text-balance sm:text-[2.6rem] sm:leading-[1.1]">{title}</h2>
        {sub && <p className="mt-4 text-lg text-muted text-pretty">{sub}</p>}
      </div>
      <div className="mt-14">{children}</div>
    </section>
  );
}

function Check({ children }: { children: React.ReactNode }) {
  return (
    <li className="flex gap-3">
      <span className="mt-0.5 grid h-5 w-5 shrink-0 place-items-center rounded-full bg-accent/12 text-accent"><Icon name="check" className="h-3.5 w-3.5" /></span>
      <span>{children}</span>
    </li>
  );
}

export default function Home() {
  return (
    <>
      <script type="application/ld+json" dangerouslySetInnerHTML={{ __html: jsonLd() }} />
      <Header />
      <main>
        {/* ---------------- Hero ---------------- */}
        <section className="relative overflow-hidden">
          <div className="hero-glow" />
          <div className="mx-auto max-w-6xl px-5 pt-20 pb-16 text-center sm:pt-28">
            <p data-reveal className="mx-auto inline-flex items-center gap-2 rounded-full border border-line bg-card px-3.5 py-1.5 text-xs font-medium text-muted">
              <Icon name="windows" className="h-3.5 w-3.5 text-accent" /> For Windows 10 &amp; 11 · One-time price
            </p>
            <h1 data-reveal style={delay(60)} className="mx-auto mt-6 max-w-4xl text-[2.6rem] font-semibold leading-[1.05] tracking-tight text-balance sm:text-6xl lg:text-[4.2rem]">
              Your Downloads folder, <span className="text-gradient">sorted for good.</span>
            </h1>
            <p data-reveal style={delay(120)} className="mx-auto mt-6 max-w-2xl text-lg text-muted text-pretty sm:text-xl">
              Sortwise files every new download, screenshot and installer into the right folder, fixes the messy names and lets you undo anything. Set it up once and stop cleaning up.
            </p>
            <div data-reveal style={delay(180)} className="mt-9 flex flex-col items-center justify-center gap-3 sm:flex-row">
              <a href={site.downloadUrl} className="btn btn-primary !h-12 !px-6 text-base">
                <Icon name="windows" className="h-4 w-4" /> Download free for {site.trialDays} days
              </a>
              <a href="#pricing" className="btn btn-ghost !h-12 !px-6 text-base">See pricing</a>
            </div>
            <p data-reveal style={delay(220)} className="mt-4 text-sm text-muted">No card needed · Works offline · Undo anything</p>

            <div data-reveal style={delay(260)} className="relative mx-auto mt-16 max-w-5xl">
              <img src="/shots/dashboard-light.webp" alt="Sortwise dashboard showing a tidiness score, free disk space and quick actions" width={1600} height={853} fetchPriority="high" className="shot only-light h-auto w-full" />
              <img src="/shots/dashboard-dark.webp" alt="Sortwise dashboard in dark mode" width={1600} height={853} loading="lazy" className="shot only-dark h-auto w-full" />
            </div>
          </div>
        </section>

        {/* ---------------- Explainer video ---------------- */}
        <Section id="video" eyebrow="Watch" title="Sortwise in 40 seconds" sub="What it does, start to finish. Captions are on screen, so it works with the sound off.">
          <div data-reveal className="mx-auto max-w-5xl">
            {/* preload="none": the 5 MB video only downloads when someone presses play */}
            <video controls preload="none" playsInline poster="/video/poster.webp" width={1920} height={1080} className="shot h-auto w-full bg-black"
              aria-label="Explainer video: how Sortwise sorts, renames and tidies files on Windows">
              <source src="/video/sortwise-explainer.mp4" type="video/mp4" />
            </video>
          </div>
        </Section>

        {/* ---------------- Before / after ---------------- */}
        <Section eyebrow="See it work" title="From chaos to folders in seconds" sub="Files that already have good names keep them. Camera-style names get a readable one with a DD-MM-YYYY date.">
          <div className="grid items-stretch gap-5 md:grid-cols-[1fr_auto_1fr]" data-reveal>
            <div className="card p-6">
              <p className="mb-4 flex items-center gap-2 text-sm font-semibold"><Icon name="folder" className="h-4 w-4 text-muted" /> Downloads, before</p>
              <ul className="space-y-2.5">
                {demo.map((d, i) => (
                  <li key={d.from} className="demo-from flex items-center gap-3 rounded-xl bg-soft px-3.5 py-2.5 font-mono text-[13px]" style={delay(i * 140)}>
                    <Icon name="file" className="h-4 w-4 shrink-0 text-muted" /><span className="truncate">{d.from}</span>
                  </li>
                ))}
              </ul>
            </div>
            <div className="hidden items-center md:flex"><span className="grid h-11 w-11 place-items-center rounded-full bg-gradient text-white shadow-lg"><Icon name="arrow" /></span></div>
            <div className="card p-6">
              <p className="mb-4 flex items-center gap-2 text-sm font-semibold"><Icon name="check" className="h-4 w-4 text-accent" /> After Sortwise</p>
              <ul className="space-y-2.5">
                {demo.map((d, i) => (
                  <li key={d.from} className="demo-to flex items-center gap-3 rounded-xl bg-soft px-3.5 py-2.5 text-[13px]" style={delay(i * 140)}>
                    <Icon name="folder" className="h-4 w-4 shrink-0 text-accent" />
                    <span className="shrink-0 font-semibold">{d.folder}</span>
                    <span className="truncate font-mono text-muted">/ {d.to}</span>
                  </li>
                ))}
              </ul>
            </div>
          </div>
        </Section>

        {/* ---------------- Features ---------------- */}
        <Section id="features" eyebrow="Everyday organizer" title="Tidy without thinking about it" sub="Everything in Basic. It runs in the background and stays out of your way.">
          <div className="grid gap-5 sm:grid-cols-2 lg:grid-cols-3">
            {features.map((f, i) => (
              <article key={f.title} data-reveal style={delay((i % 3) * 80)} className="card lift p-6">
                <span className="grid h-10 w-10 place-items-center rounded-xl bg-accent/10 text-accent"><Icon name={f.icon} /></span>
                <h3 className="mt-5 text-lg font-semibold">{f.title}</h3>
                <p className="mt-2 leading-relaxed text-muted">{f.text}</p>
              </article>
            ))}
          </div>
        </Section>

        {/* ---------------- Pro tools ---------------- */}
        <Section id="pro" eyebrow="Sortwise Pro" title={<>Six power tools, <span className="text-gradient">one app</span></>} sub="Free up space, kill duplicates and handle the jobs that usually need three separate programs.">
          <div className="grid gap-5 sm:grid-cols-2 lg:grid-cols-3">
            {pro.map((f, i) => (
              <article key={f.title} data-reveal style={delay((i % 3) * 80)} className="card lift p-6">
                <span className="grid h-10 w-10 place-items-center rounded-xl bg-gradient text-white"><Icon name={f.icon} /></span>
                <h3 className="mt-5 text-lg font-semibold">{f.title}</h3>
                <p className="mt-2 leading-relaxed text-muted">{f.text}</p>
              </article>
            ))}
          </div>
          <div className="mt-14 grid gap-5 md:grid-cols-2" data-reveal>
            <img src="/shots/duplicates.webp" alt="Duplicate Finder listing exact copies with a keep-newest option" width={1600} height={853} loading="lazy" className="shot h-auto w-full" />
            <img src="/shots/cleaner.webp" alt="Storage Cleaner showing temp files and Windows leftovers that can be removed" width={1600} height={853} loading="lazy" className="shot h-auto w-full" />
          </div>
        </Section>

        {/* ---------------- How it works ---------------- */}
        <Section eyebrow="How it works" title="Set up once. Done.">
          <ol className="grid gap-5 md:grid-cols-3">
            {steps.map((s, i) => (
              <li key={s.n} data-reveal style={delay(i * 100)} className="card p-6">
                <span className="text-gradient text-4xl font-semibold">{s.n}</span>
                <h3 className="mt-3 text-lg font-semibold">{s.title}</h3>
                <p className="mt-2 leading-relaxed text-muted">{s.text}</p>
              </li>
            ))}
          </ol>
        </Section>

        {/* ---------------- Pricing ---------------- */}
        <Section id="pricing" eyebrow="Pricing" title="Pay once. Keep it forever." sub={`No subscription. Each licence works on ${site.pcsPerKey} PCs and includes every 1.x update.`}>
          <div className="mx-auto grid max-w-4xl gap-6 md:grid-cols-2">
            <div data-reveal className="card flex flex-col p-8">
              <h3 className="text-lg font-semibold">Basic</h3>
              <p className="mt-1 text-sm text-muted">The automatic organizer</p>
              <p className="mt-6 flex items-baseline gap-1"><span className="text-5xl font-semibold tracking-tight">${site.prices.basic}</span><span className="text-muted">one-time</span></p>
              <ul className="mt-8 space-y-3 text-[15px]">
                <Check>Auto-sort Downloads, Desktop and more</Check>
                <Check>Smart renaming with DD-MM-YYYY dates</Check>
                <Check>Sort only, rename only, or both</Check>
                <Check>Rules, recipes and preview</Check>
                <Check>Full activity log and undo</Check>
              </ul>
              <a href={site.buyBasic} className="btn btn-ghost mt-10 w-full">Buy Basic</a>
            </div>
            <div data-reveal style={delay(100)} className="relative flex flex-col rounded-[1.25rem] bg-gradient p-px shadow-xl">
              <div className="flex flex-1 flex-col rounded-[calc(1.25rem-1px)] bg-card p-8">
                <div className="flex items-center justify-between">
                  <h3 className="text-lg font-semibold">Pro</h3>
                  <span className="rounded-full bg-gradient px-2.5 py-1 text-xs font-semibold text-white">Most popular</span>
                </div>
                <p className="mt-1 text-sm text-muted">Organizer plus every power tool</p>
                <p className="mt-6 flex items-baseline gap-1"><span className="text-5xl font-semibold tracking-tight">${site.prices.pro}</span><span className="text-muted">one-time</span></p>
                <ul className="mt-8 space-y-3 text-[15px]">
                  <Check>Everything in Basic</Check>
                  <Check>Duplicate Finder and Storage Cleaner</Check>
                  <Check>Bulk Renamer, Image Tools, PDF Tools</Check>
                  <Check>Drop Shelf and Explorer right-click menu</Check>
                  <Check>Weekly auto clean-up and low-disk alerts</Check>
                </ul>
                <a href={site.buyPro} className="btn btn-primary mt-10 w-full">Buy Pro</a>
              </div>
            </div>
          </div>
          <p className="mt-8 text-center text-sm text-muted" data-reveal>
            {site.trialDays}-day free trial of everything · {site.refundDays}-day money-back guarantee · Secure checkout by Dodo Payments
          </p>
        </Section>

        {/* ---------------- FAQ ---------------- */}
        <Section id="faq" eyebrow="FAQ" title="Questions, answered">
          <div className="mx-auto max-w-3xl divide-y divide-line overflow-hidden rounded-[1.25rem] border border-line bg-card">
            {faqs.map((f) => (
              <details key={f.q} className="group px-6" data-reveal>
                <summary className="flex items-center justify-between gap-6 py-5 font-medium">
                  {f.q}
                  <span className="chev grid h-7 w-7 shrink-0 place-items-center rounded-full border border-line text-muted"><Icon name="plus" className="h-3.5 w-3.5" /></span>
                </summary>
                <p className="-mt-1 pb-5 leading-relaxed text-muted">{f.a}</p>
              </details>
            ))}
          </div>
        </Section>

        {/* ---------------- Download ---------------- */}
        <section id="download" className="mx-auto max-w-6xl px-5 pb-28">
          <div data-reveal className="relative overflow-hidden rounded-[1.75rem] bg-gradient px-6 py-16 text-center text-white sm:px-16">
            <h2 className="mx-auto max-w-2xl text-3xl font-semibold tracking-tight text-balance sm:text-5xl">Give your PC a fresh start</h2>
            <p className="mx-auto mt-4 max-w-xl text-lg text-white/85">Try every feature free for {site.trialDays} days. If it doesn’t save you time, don’t pay a thing.</p>
            <a href={site.downloadUrl} className="btn mt-9 !h-12 bg-white !px-7 text-base text-[#3b3fd8] hover:-translate-y-px">
              <Icon name="windows" className="h-4 w-4" /> Download Sortwise {site.version}
            </a>
            <p className="mt-4 text-sm text-white/75">Windows 10 &amp; 11 · 64-bit · about 80 MB</p>
          </div>
        </section>
      </main>
      <Footer />
    </>
  );
}
