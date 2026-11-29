/** The app icon (gradient tile + three sorted bars), drawn to match tools/make-icon.ps1. */
export function LogoMark({ className = 'h-8 w-8' }: { className?: string }) {
  return (
    <svg viewBox="0 0 100 100" className={className} aria-hidden>
      <defs>
        <linearGradient id="sw-g" x1="0" y1="0" x2="1" y2="1">
          <stop offset="0" stopColor="#6E5BFF" />
          <stop offset="1" stopColor="#2FB6FF" />
        </linearGradient>
      </defs>
      <rect width="100" height="100" rx="24" fill="url(#sw-g)" />
      <rect x="24" y="25" width="54" height="11" rx="5.5" fill="#fff" />
      <rect x="24" y="44.5" width="40" height="11" rx="5.5" fill="#fff" fillOpacity=".88" />
      <rect x="24" y="64" width="26" height="11" rx="5.5" fill="#fff" fillOpacity=".75" />
    </svg>
  );
}

export function Logo() {
  return (
    <span className="flex items-center gap-2.5 font-semibold tracking-tight text-ink">
      <LogoMark />
      <span className="text-[1.05rem]">Sortwise</span>
    </span>
  );
}
