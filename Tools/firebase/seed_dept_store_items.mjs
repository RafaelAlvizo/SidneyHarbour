// Load the department store catalog into Firebase without overwriting anything an administrator changed.
//
//   cd ../SidneyAdmin            (any folder where `firebase-admin` is installed: npm i firebase-admin)
//   set GOOGLE_APPLICATION_CREDENTIALS=C:\path\service-account.json
//   node <SidneyHarbour>/Tools/firebase/seed_dept_store_items.mjs --database-url https://<project>-default-rtdb.firebaseio.com [--dry-run]
//
// For every record in Docs/firebase/store_items.seed.json (one per item, keyed by its permanent id):
//   * missing in the database  -> created as it is (price null = not set, active true), with createdAt / updatedAt;
//   * already there             -> only the asset fields that are missing are filled in (assetRef, assetKey, modelRef,
//                                  previewRef, previewKey, inventoryId, itemType, placement, decorGroup, store, schema);
//                                  price, active, name, description, section, category and sortOrder are never touched.
// Nothing is deleted. Writes go to sidneyHarbor/store/items/<id>.
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { createRequire } from 'node:module';

const require = createRequire(join(process.cwd(), 'package.json'));
const admin = require('firebase-admin');

const args = process.argv.slice(2);
const dry = args.includes('--dry-run');
const at = args.indexOf('--database-url');
const databaseURL = at >= 0 ? args[at + 1] : process.env.FIREBASE_DATABASE_URL;
if (!databaseURL) { console.error('Pass --database-url https://<project>-default-rtdb.firebaseio.com (or set FIREBASE_DATABASE_URL).'); process.exit(2); }

const here = dirname(fileURLToPath(import.meta.url));
const seed = JSON.parse(readFileSync(join(here, '..', '..', 'Docs', 'firebase', 'store_items.seed.json'), 'utf8'));
const ASSET_FIELDS = ['assetRef', 'assetKey', 'modelRef', 'previewRef', 'previewKey', 'inventoryId', 'itemType', 'placement', 'decorGroup', 'store', 'schema', 'currency', 'sectionName', 'room'];

admin.initializeApp({ credential: admin.credential.applicationDefault(), databaseURL });
const items = admin.database().ref('sidneyHarbor/store/items');
const existing = (await items.get()).val() || {};

let created = 0, filled = 0, same = 0;
const updates = {};
for (const [id, rec] of Object.entries(seed)) {
  const have = existing[id];
  if (!have) {
    const r = { ...rec, createdAt: admin.database.ServerValue.TIMESTAMP, updatedAt: admin.database.ServerValue.TIMESTAMP };
    delete r.price;                       // null: not set (the database stores no nulls)
    updates[id] = r; created++;
    continue;
  }
  let any = false;
  for (const f of ASSET_FIELDS) if (have[f] === undefined && rec[f] !== undefined && rec[f] !== null) { updates[`${id}/${f}`] = rec[f]; any = true; }
  if (any) { updates[`${id}/updatedAt`] = admin.database.ServerValue.TIMESTAMP; filled++; } else same++;
}
const extra = Object.keys(existing).filter(id => !seed[id]);
console.log(`${created} to create, ${filled} to complete, ${same} unchanged` + (extra.length ? `; ${extra.length} records not in the seed are left alone: ${extra.join(', ')}` : ''));
if (dry) { console.log('dry run: nothing written'); process.exit(0); }
if (Object.keys(updates).length) await items.update(updates);
console.log('done');
process.exit(0);
