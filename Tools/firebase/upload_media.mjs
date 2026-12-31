// Upload Media/ to Firebase Storage, where the game loads it from (Docs/MEDIA.md).
//
//   cd ../SidneyAdmin            (any folder where `firebase-admin` is installed: npm i firebase-admin)
//   set GOOGLE_APPLICATION_CREDENTIALS=C:\path\service-account.json       (never inside this repository)
//   node <SidneyHarbour>/Tools/firebase/upload_media.mjs --bucket <project>.firebasestorage.app [--dry-run]
//
// Media/images/ui/phone/x.png goes to sidneyHarbor/images/ui/phone/x.png.  For every file:
//   * the same file is there already      -> nothing is uploaded;
//   * another file has that name          -> refused: players keep what they downloaded, so a changed file needs a new name;
//   * the same contents have another name -> said so, and not uploaded: use the one that is there.
// Nothing is deleted or overwritten.
import { createHash } from 'node:crypto';
import { readdirSync, readFileSync } from 'node:fs';
import { dirname, extname, join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
import { createRequire } from 'node:module';

const require = createRequire(join(process.cwd(), 'package.json'));
const admin = require('firebase-admin');

const args = process.argv.slice(2);
const dry = args.includes('--dry-run');
const at = args.indexOf('--bucket');
const storageBucket = at >= 0 ? args[at + 1] : process.env.FIREBASE_STORAGE_BUCKET;
if (!storageBucket) { console.error('Pass --bucket <project>.firebasestorage.app (storageBucket in env.local.txt).'); process.exit(2); }

const Root = 'sidneyHarbor/';
const types = { '.png': 'image/png', '.jpg': 'image/jpeg', '.jpeg': 'image/jpeg', '.webp': 'image/webp', '.gif': 'image/gif', '.svg': 'image/svg+xml',
  '.mp4': 'video/mp4', '.webm': 'video/webm', '.wav': 'audio/wav', '.mp3': 'audio/mpeg', '.ogg': 'audio/ogg', '.glb': 'model/gltf-binary',
  '.gltf': 'model/gltf+json', '.ttf': 'font/ttf', '.otf': 'font/otf', '.woff2': 'font/woff2' };
const media = join(dirname(fileURLToPath(import.meta.url)), '..', '..', 'Media');
const files = readdirSync(media, { recursive: true, withFileTypes: true }).filter(f => f.isFile() && !f.name.startsWith('.')).map(f => join(f.parentPath ?? f.path, f.name));

admin.initializeApp({ credential: admin.credential.applicationDefault(), storageBucket });
const bucket = admin.storage().bucket();
const [there] = await bucket.getFiles({ prefix: Root });
const byName = new Map(there.map(f => [f.name, f.metadata.md5Hash])), byHash = new Map(there.map(f => [f.metadata.md5Hash, f.name]));

let uploaded = 0, same = 0, refused = 0;
for (const file of files) {
  const name = Root + relative(media, file).replaceAll('\\', '/');
  const hash = createHash('md5').update(readFileSync(file)).digest('base64');
  if (byName.get(name) === hash) { same++; continue; }
  if (byName.has(name)) { console.error(`REFUSED ${name}: another file has this name; give the new one a new name`); refused++; continue; }
  if (byHash.has(hash)) { console.error(`REFUSED ${name}: the same file is there as ${byHash.get(hash)}; use that one`); refused++; continue; }
  if (!dry) await bucket.upload(file, { destination: name, metadata: { contentType: types[extname(file).toLowerCase()] ?? 'application/octet-stream', cacheControl: 'public, max-age=31536000, immutable' } });
  byName.set(name, hash); byHash.set(hash, name); uploaded++;
  console.log((dry ? 'would upload ' : 'uploaded ') + name);
}
console.log(`${uploaded} ${dry ? 'to upload' : 'uploaded'}, ${same} already there, ${refused} refused`);
process.exit(refused ? 1 : 0);
