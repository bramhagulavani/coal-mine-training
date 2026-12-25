#!/usr/bin/env node
/**
 * Non-destructive database consolidation for CoalMineVR Trainer Dashboard.
 *
 * What it does:
 *   1. Copies dashboard auth collections (users, access_tokens, password_resets)
 *      from the URI's default database (often "test" when the Atlas URI has no
 *      database path) into the canonical database (MONGODB_DB || "coalminevr").
 *   2. Merges every session document from legacy collections
 *      (coalminevr.sessions_test, test.sessions, test.sessions_test) into the
 *      canonical `sessions` collection, keyed by sessionId.
 *   3. Creates the standard indexes on the canonical collections.
 *
 * Safety:
 *   - Never deletes or overwrites existing canonical documents.
 *   - Existing fields on a canonical document are kept; only missing fields
 *     from a legacy copy are filled in.
 *   - Legacy collections are left untouched as a backup.
 *   - Safe to run multiple times (idempotent).
 *
 * Usage:
 *   npm run migrate-db
 */
'use strict';

const path = require('path');
require(path.join(__dirname, '..', 'node_modules', 'dotenv')).config({
  path: path.join(__dirname, '..', '.env')
});
const { MongoClient } = require(path.join(__dirname, '..', 'node_modules', 'mongodb'));

const MONGODB_URI = process.env.MONGODB_URI || 'mongodb://127.0.0.1:27017/coalminevr';
const TARGET_DB = process.env.MONGODB_DB || 'coalminevr';

function uriDatabaseName(uri) {
  const match = String(uri).match(/^mongodb(?:\+srv)?:\/\/[^/]+\/([^?]*)/);
  const name = match && match[1] ? decodeURIComponent(match[1]) : '';
  return name || 'test'; // MongoDB driver default when the URI has no database path
}

const SOURCE_DB = uriDatabaseName(MONGODB_URI);

// The Atlas URI previously had no database path, so the driver wrote auth data
// into "test". Always check both the URI database and "test" as legacy sources.
const LEGACY_SOURCE_DBS = Array.from(new Set([SOURCE_DB, 'test'])).filter((name) => name !== TARGET_DB);

const AUTH_COLLECTIONS = [
  { name: 'users', matchField: 'email' },
  { name: 'access_tokens', matchField: 'tokenHash' },
  { name: 'password_resets', matchField: null }
];

async function migrateAuthCollections(client, log) {
  if (!LEGACY_SOURCE_DBS.length) {
    log(`Auth collections already target "${TARGET_DB}". Skipping copy.`);
    return;
  }

  const target = client.db(TARGET_DB);

  for (const sourceDbName of LEGACY_SOURCE_DBS) {
    const source = client.db(sourceDbName);
    for (const { name, matchField } of AUTH_COLLECTIONS) {
      const sourceExists = await source.listCollections({ name }, { nameOnly: true }).hasNext();
      if (!sourceExists) continue;

      const docs = await source.collection(name).find({}).toArray();
      if (!docs.length) continue;

      let copied = 0;
      let skipped = 0;
      for (const doc of docs) {
        const existingById = await target.collection(name).findOne({ _id: doc._id });
        if (existingById) {
          skipped++;
          continue;
        }
        if (matchField && doc[matchField] !== undefined && doc[matchField] !== null && doc[matchField] !== '') {
          const existingByField = await target.collection(name).findOne({ [matchField]: doc[matchField] });
          if (existingByField) {
            skipped++;
            continue;
          }
        }
        await target.collection(name).insertOne(doc);
        copied++;
      }
      log(`auth.${name}: copied ${copied}, skipped ${skipped} (source "${sourceDbName}" -> "${TARGET_DB}")`);
    }
  }
}

async function createCanonicalIndexes(client, log) {
  const db = client.db(TARGET_DB);
  const specs = [
    ['sessions', { sessionId: 1 }, { unique: true, sparse: true, name: 'sessionId_1' }],
    ['sessions', { timestamp: -1 }, { name: 'timestamp_-1' }],
    ['sessions', { trainingSessionId: 1, startedAt: 1 }, { name: 'trainingSessionId_1_startedAt_1' }],
    ['sessions', { traineeId: 1, timestamp: -1 }, { name: 'traineeId_1_timestamp_-1' }],
    ['sessions', { scenario: 1, timestamp: -1 }, { name: 'scenario_1_timestamp_-1' }],
    ['sessions', { status: 1, timestamp: -1 }, { name: 'status_1_timestamp_-1' }],
    ['users', { email: 1 }, { unique: true, name: 'email_1' }],
    ['access_tokens', { tokenHash: 1 }, { unique: true, name: 'tokenHash_1' }],
    ['password_resets', { userId: 1 }, { name: 'userId_1' }]
  ];

  for (const [collection, keys, options] of specs) {
    try {
      await db.collection(collection).createIndex(keys, options);
    } catch (error) {
      log(`index warning on ${collection} (${JSON.stringify(keys)}): ${error.message}`);
    }
  }
  log('Standard indexes ensured on canonical collections.');
}

async function mergeSessions(client, log) {
  const target = client.db(TARGET_DB).collection('sessions');
  const sourceCollections = [];
  for (const sourceDbName of LEGACY_SOURCE_DBS) {
    sourceCollections.push({ db: sourceDbName, collection: 'sessions' });
    sourceCollections.push({ db: sourceDbName, collection: 'sessions_test' });
  }
  sourceCollections.push({ db: TARGET_DB, collection: 'sessions_test' });

  const totals = { inserted: 0, patched: 0, unchanged: 0 };

  for (const sourceRef of sourceCollections) {
    const sourceDb = client.db(sourceRef.db);
    const exists = await sourceDb
      .listCollections({ name: sourceRef.collection }, { nameOnly: true })
      .hasNext();
    if (!exists) continue;

    const collection = sourceDb.collection(sourceRef.collection);
    const total = await collection.countDocuments();
    if (!total) {
      log(`sessions source ${sourceRef.db}.${sourceRef.collection}: 0 documents - skipped.`);
      continue;
    }

    let inserted = 0;
    let patched = 0;
    let unchanged = 0;
    const cursor = collection.find({});
    for await (const doc of cursor) {
      const query = doc.sessionId
        ? { sessionId: doc.sessionId }
        : { _id: doc._id };
      let existing = await target.findOne(query);
      if (!existing && doc._id !== undefined) {
        existing = await target.findOne({ _id: doc._id });
      }

      if (!existing) {
        await target.insertOne(doc);
        inserted++;
        continue;
      }

      // Keep canonical values, only backfill fields that are missing there.
      const missing = {};
      for (const [key, value] of Object.entries(doc)) {
        if (key === '_id') continue;
        if (existing[key] === undefined ||
            existing[key] === null ||
            (existing[key] === '' && value !== '' && value !== undefined && value !== null)) {
          missing[key] = value;
        }
      }
      if (Object.keys(missing).length) {
        await target.updateOne({ _id: existing._id }, { $set: missing });
        patched++;
      } else {
        unchanged++;
      }
    }

    totals.inserted += inserted;
    totals.patched += patched;
    totals.unchanged += unchanged;
    log(
      `sessions source ${sourceRef.db}.${sourceRef.collection}: ${total} docs ` +
        `(inserted ${inserted}, patched ${patched}, already present ${unchanged})`
    );
  }

  log(
    `sessions merge complete: inserted ${totals.inserted}, patched ${totals.patched}, ` +
      `unchanged ${totals.unchanged}. Source collections were left untouched.`
  );
}

async function printSummary(client, log) {
  const db = client.db(TARGET_DB);
  const collections = await db.listCollections().toArray();
  log(`\nCanonical database "${TARGET_DB}" now contains:`);
  for (const col of collections.sort((a, b) => a.name.localeCompare(b.name))) {
    const count = await db.collection(col.name).countDocuments();
    log(`  - ${col.name}: ${count} docs`);
  }
}

(async () => {
  const log = (msg) => console.log(`[migrate-db] ${msg}`);
  log(`URI database: "${SOURCE_DB}" | canonical database: "${TARGET_DB}"`);

  const client = new MongoClient(MONGODB_URI);
  await client.connect();
  try {
    await migrateAuthCollections(client, log);
    await mergeSessions(client, log);
    await createCanonicalIndexes(client, log);
    await printSummary(client, log);
    log('\nMigration finished. Nothing was deleted.');
  } finally {
    await client.close();
  }
})().catch((error) => {
  console.error('[migrate-db] FAILED:', error);
  process.exit(1);
});
