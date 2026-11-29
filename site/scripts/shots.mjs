// Converts the app screenshots into small WebP files for the site (run: npm run shots).
import sharp from 'sharp';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const src = path.resolve(here, '../../tests/ui-results');
const out = path.resolve(here, '../public/shots');
const shots = {
  'dashboard-dark': '01-dashboard.png', 'dashboard-light': '06-dashboard-light.png',
  'folders': '02-folders.png', 'duplicates': '09-duplicates.png', 'cleaner': '10-cleaner.png',
  'renamer': '11-renamer.png', 'pdf': '13-pdf.png', 'images': '12-images.png',
};
for (const [name, file] of Object.entries(shots)) {
  const img = sharp(path.join(src, file));
  const { width, height } = await img.metadata();
  // trim the 9px window shadow border the screenshot tool captures, then scale to 1600px wide
  const cropped = img.extract({ left: 9, top: 9, width: width - 18, height: height - 14 });
  const info = await cropped.resize({ width: 1600 }).webp({ quality: 80, effort: 6 }).toFile(path.join(out, `${name}.webp`));
  console.log(`${name}.webp  ${info.width}x${info.height}  ${(info.size / 1024).toFixed(0)} KB`);
}
