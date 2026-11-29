import Link from 'next/link';
import { Header, Footer } from './components/Chrome';

export default function NotFound() {
  return (
    <>
      <Header />
      <main className="mx-auto flex max-w-xl flex-col items-center px-5 py-32 text-center">
        <p className="text-gradient text-6xl font-semibold">404</p>
        <h1 className="mt-4 text-2xl font-semibold">This page got filed somewhere else</h1>
        <p className="mt-3 text-muted">The link may be old or mistyped.</p>
        <Link href="/" className="btn btn-primary mt-8">Back to home</Link>
      </main>
      <Footer />
    </>
  );
}
