require('dotenv').config();
const express = require('express');
const mongoose = require('mongoose');
const cors = require('cors');
const crypto = require('crypto');
const fs = require('fs');
const path = require('path');
const { PassThrough } = require('stream');
const { buildSessionReport } = require('./lib/pdfReport');

const app = express();
const PORT = process.env.PORT || 3000;
const MONGODB_URI = process.env.MONGODB_URI || 'mongodb://127.0.0.1:27017/coalminevr';
// Always pin the database name. Atlas URIs copied without a path (e.g. "...mongodb.net/")
// otherwise make Mongoose silently fall back to the "test" database, splitting users and
// sessions across two databases.
const MONGODB_DB = process.env.MONGODB_DB || 'coalminevr';

// ==========================================
// Database connection (serverless-safe)
// ==========================================
// Vercel reuses a warm function instance, so the connection promise is cached
// instead of calling mongoose.connect() on every request. A failed attempt is
// cleared so the next request can retry (e.g. during an Atlas cold start).
let dbPromise = null;

function connectDb() {
  if (!dbPromise) {
    dbPromise = mongoose.connect(MONGODB_URI, { dbName: MONGODB_DB })
      .then(async () => {
        await ensureDefaultAdmin();
        return mongoose.connection;
      })
      .catch((error) => {
        dbPromise = null;
        throw error;
      });
  }
  return dbPromise;
}

// ==========================================
// Middleware
// ==========================================
app.use(cors());
app.use(express.json({ limit: '2mb' }));

// Incoming request logger (helpful for tracking Unity VR / AR payload submissions)
app.use((req, res, next) => {
  const timestamp = new Date().toISOString();
  const sid = req.params && req.params.sessionId ? ` session=${req.params.sessionId}` : '';
  console.log(`[${timestamp}] ${req.method} ${req.originalUrl}${sid}`);
  next();
});

// Root landing route. Registered before the database middleware so it still
// answers (and proves the function boots) even if MongoDB is unreachable.
// When `public/index.html` exists (single-project deploy) the dashboard is served
// here; Vercel usually serves it from the CDN first, this is the fallback.
app.get('/', (req, res) => {
  const indexFile = path.join(__dirname, 'public', 'index.html');
  if (fs.existsSync(indexFile)) return res.sendFile(indexFile);

  res.status(200).json({
    service: 'CoalMineVR Backend',
    status: 'ok',
    database: ['disconnected', 'connected', 'connecting', 'disconnecting'][mongoose.connection.readyState] || 'unknown',
    endpoints: {
      health: '/health',
      auth: '/api/auth/login',
      sessions: '/api/sessions',
      startSession: '/api/sessions/start',
      report: '/api/sessions/:sessionId/report.pdf'
    }
  });
});

// Local-only static assets (Vercel serves public/** from its CDN instead).
app.use(express.static(path.join(__dirname, 'public'), { index: false }));

// Ensure MongoDB is connected before any data route runs. /health stays open so
// monitoring can still report a degraded database.
app.use(async (req, res, next) => {
  if (req.path === '/health' || req.method === 'OPTIONS') return next();
  try {
    await connectDb();
    return next();
  } catch (error) {
    console.error('MongoDB connection failed:', error.message);
    return res.status(503).json({
      success: false,
      error: 'Database unavailable',
      message: 'The backend could not reach MongoDB. Check MONGODB_URI and Atlas network access.'
    });
  }
});

// ==========================================
// Session Schema & Model
// ==========================================
const competencySchema = new mongoose.Schema(
  {
    code: { type: String, trim: true, default: '' },
    title: { type: String, trim: true, default: '' },
    correct: { type: Boolean, default: false },
    points: { type: Number, default: 0 },
    maxPoints: { type: Number, default: 0 },
    note: { type: String, trim: true, default: '' }
  },
  { _id: false }
);

const eventSchema = new mongoose.Schema(
  {
    eventId: { type: String, trim: true, required: true },
    at: { type: Date, default: Date.now },
    elapsedSeconds: { type: Number, default: 0 },
    phase: { type: String, trim: true, default: '' },
    type: { type: String, trim: true, default: 'event' },
    severity: { type: String, trim: true, default: 'info' },
    title: { type: String, trim: true, default: '' },
    detail: { type: String, trim: true, default: '' },
    points: { type: Number, default: 0 }
  },
  { _id: false }
);

const sessionSchema = new mongoose.Schema(
  {
    sessionId: {
      type: String,
      required: [true, 'sessionId is required'],
      trim: true
    },
    traineeId: {
      type: String,
      required: [true, 'traineeId is required'],
      trim: true
    },
    mode: {
      type: String,
      required: [true, 'mode is required'],
      enum: {
        values: ['AR', 'VR', 'AR / VR'],
        message: 'Invalid mode: "{VALUE}". Mode must be either "AR" or "VR"'
      },
      uppercase: true,
      trim: true
    },
    trainingSession: { type: Boolean, default: false },
    trainingSessionId: { type: String, trim: true },
    scenario: {
      type: String,
      trim: true,
      default: 'UNKNOWN'
    },
    scenarioTitle: {
      type: String,
      trim: true,
      default: ''
    },
    status: {
      type: String,
      enum: {
        values: ['in_progress', 'completed', 'abandoned'],
        message: 'Invalid status: "{VALUE}"'
      },
      default: 'in_progress'
    },
    score: {
      type: Number,
      required: [true, 'score is required'],
      min: [0, 'score cannot be negative'],
      default: 0
    },
    totalAnswered: {
      type: Number,
      required: [true, 'totalAnswered is required'],
      min: [0, 'totalAnswered cannot be negative'],
      default: 0
    },
    percentage: {
      type: Number,
      min: 0,
      max: 100,
      default: 0
    },
    passMark: {
      type: Number,
      min: 0,
      max: 1,
      default: 0.7
    },
    passed: {
      type: Boolean,
      default: false
    },
    startedAt: {
      type: Date,
      default: Date.now
    },
    completedAt: {
      type: Date
    },
    durationSeconds: {
      type: Number,
      min: 0,
      default: 0
    },
    deviceModel: {
      type: String,
      trim: true,
      default: 'Unknown Device'
    },
    deviceOs: {
      type: String,
      trim: true,
      default: ''
    },
    appVersion: {
      type: String,
      trim: true,
      default: ''
    },
    controlMode: {
      type: String,
      trim: true,
      default: ''
    },
    competencies: {
      type: [competencySchema],
      default: []
    },
    events: {
      type: [eventSchema],
      default: []
    },
    outcomeSummary: {
      type: String,
      trim: true,
      default: ''
    },
    errorCount: {
      type: Number,
      min: 0,
      default: 0
    },
    legacy: {
      type: Boolean,
      default: false
    },
    // Kept for backwards compatibility with older dashboard builds / APKs.
    timestamp: {
      type: Date,
      default: Date.now
    }
  },
  {
    versionKey: false,
    timestamps: true
  }
);

// Optimize dashboard queries / enforce idempotency.
// `sparse` keeps older documents (created before session IDs existed) from breaking the index.
sessionSchema.index({ sessionId: 1 }, { unique: true, sparse: true });
sessionSchema.index({ timestamp: -1 });
sessionSchema.index({ trainingSessionId: 1, startedAt: 1 });
sessionSchema.index({ traineeId: 1, timestamp: -1 });
sessionSchema.index({ scenario: 1, timestamp: -1 });
sessionSchema.index({ status: 1, timestamp: -1 });

const Session = mongoose.model('Session', sessionSchema, 'sessions');

// ==========================================
// Authentication Schema & Models
// ==========================================
const userSchema = new mongoose.Schema(
  {
    name: { type: String, trim: true, default: '' },
    email: {
      type: String,
      required: true,
      unique: true,
      lowercase: true,
      trim: true
    },
    passwordHash: { type: String, required: true },
    role: { type: String, enum: ['admin', 'user'], default: 'user' },
    label: { type: String, trim: true, default: '' },
    // null means unrestricted access (never expires)
    expiresAt: { type: Date, default: null },
    tokenVersion: { type: Number, default: 0 },
    lastLoginAt: { type: Date, default: null }
  },
  { versionKey: false, timestamps: true }
);

const accessTokenSchema = new mongoose.Schema(
  {
    tokenHash: { type: String, required: true, unique: true, index: true },
    role: { type: String, enum: ['admin', 'user'], default: 'user' },
    label: { type: String, trim: true, default: '' },
    createdBy: { type: mongoose.Schema.Types.ObjectId, ref: 'User', default: null },
    createdByEmail: { type: String, trim: true, lowercase: true, default: '' },
    // null means the token never expires
    expiresAt: { type: Date, default: null },
    usedAt: { type: Date, default: null },
    usedByEmail: { type: String, trim: true, lowercase: true, default: '' },
    revokedAt: { type: Date, default: null }
  },
  { versionKey: false, timestamps: true }
);

const passwordResetSchema = new mongoose.Schema(
  {
    userId: { type: mongoose.Schema.Types.ObjectId, ref: 'User', required: true, index: true },
    email: { type: String, required: true, lowercase: true, trim: true },
    status: { type: String, enum: ['pending', 'code_issued', 'completed'], default: 'pending' },
    codeHash: { type: String, default: '' },
    codeExpiresAt: { type: Date, default: null },
    requestedAt: { type: Date, default: Date.now },
    issuedBy: { type: mongoose.Schema.Types.ObjectId, ref: 'User', default: null },
    issuedAt: { type: Date, default: null },
    completedAt: { type: Date, default: null }
  },
  { versionKey: false, timestamps: true }
);

const User = mongoose.model('User', userSchema, 'users');
const AccessToken = mongoose.model('AccessToken', accessTokenSchema, 'access_tokens');
const PasswordReset = mongoose.model('PasswordReset', passwordResetSchema, 'password_resets');

// ==========================================
// Auth Helpers
// ==========================================
const AUTH_SECRET = process.env.AUTH_SECRET || 'coalminevr-dev-secret-change-in-production';
const SESSION_TTL_MS = Math.max(1, Number(process.env.AUTH_SESSION_HOURS) || 24 * 7) * 60 * 60 * 1000;
const RESET_CODE_TTL_MS = 30 * 60 * 1000;

const DEFAULT_ADMIN_EMAIL = String(process.env.DEFAULT_ADMIN_EMAIL || 'coalvradmin@gmail.com').trim().toLowerCase();
const DEFAULT_ADMIN_PASSWORD = process.env.DEFAULT_ADMIN_PASSWORD || 'admin#VR321';

function normalizeEmail(value) {
  return String(value || '').trim().toLowerCase();
}

function hashPassword(password) {
  const salt = crypto.randomBytes(16).toString('hex');
  const hash = crypto.scryptSync(String(password), salt, 64).toString('hex');
  return `${salt}:${hash}`;
}

function verifyPassword(password, stored) {
  if (!stored || typeof stored !== 'string' || !stored.includes(':')) return false;
  const [salt, hash] = stored.split(':');
  try {
    const expected = Buffer.from(hash, 'hex');
    const candidate = crypto.scryptSync(String(password), salt, expected.length);
    return expected.length === candidate.length && crypto.timingSafeEqual(expected, candidate);
  } catch {
    return false;
  }
}

function sha256(value) {
  return crypto.createHash('sha256').update(String(value)).digest('hex');
}

function signSessionToken(user) {
  const payload = {
    sub: String(user._id),
    role: user.role,
    tv: user.tokenVersion || 0,
    exp: Date.now() + SESSION_TTL_MS
  };
  const body = Buffer.from(JSON.stringify(payload)).toString('base64url');
  const signature = crypto.createHmac('sha256', AUTH_SECRET).update(body).digest('base64url');
  return `${body}.${signature}`;
}

function verifySessionToken(token) {
  if (!token || typeof token !== 'string') return null;
  const parts = token.split('.');
  if (parts.length !== 2) return null;
  const [body, signature] = parts;
  const expected = crypto.createHmac('sha256', AUTH_SECRET).update(body).digest('base64url');
  const sigBuf = Buffer.from(signature);
  const expBuf = Buffer.from(expected);
  if (sigBuf.length !== expBuf.length || !crypto.timingSafeEqual(sigBuf, expBuf)) return null;
  try {
    const payload = JSON.parse(Buffer.from(body, 'base64url').toString('utf8'));
    if (!payload || !payload.sub || !payload.exp || payload.exp < Date.now()) return null;
    return payload;
  } catch {
    return null;
  }
}

function generateAccessToken() {
  const raw = crypto.randomBytes(12).toString('hex').toUpperCase();
  return `CMVR-${raw.slice(0, 6)}-${raw.slice(6, 12)}-${raw.slice(12, 18)}-${raw.slice(18, 24)}`;
}

function generateResetCode() {
  return `RX-${crypto.randomBytes(4).toString('hex').toUpperCase()}`;
}

function sanitizeUser(user) {
  return {
    id: String(user._id),
    name: user.name || '',
    email: user.email,
    role: user.role,
    label: user.label || '',
    expiresAt: user.expiresAt || null,
    createdAt: user.createdAt,
    lastLoginAt: user.lastLoginAt
  };
}

function isAccountExpired(user) {
  return Boolean(user && user.expiresAt && new Date(user.expiresAt).getTime() <= Date.now());
}

// Filter fragment that matches tokens which are still valid: either they have
// no expiry at all (unrestricted access) or their expiry is in the future.
function activeTokenExpiryFilter(now = new Date()) {
  return {
    $or: [
      { expiresAt: null },
      { expiresAt: { $exists: false } },
      { expiresAt: { $gt: now } }
    ]
  };
}

function isValidEmail(value) {
  return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(String(value || ''));
}

function validatePassword(password) {
  if (typeof password !== 'string' || password.length < 8) {
    return 'Password must be at least 8 characters long';
  }
  if (password.length > 200) return 'Password is too long';
  return null;
}

async function ensureDefaultAdmin() {
  try {
    const existing = await User.findOne({ email: DEFAULT_ADMIN_EMAIL });
    if (existing) {
      if (existing.role !== 'admin') {
        existing.role = 'admin';
        await existing.save();
      }
      return existing;
    }
    return await User.create({
      name: 'CoalMineVR Admin',
      email: DEFAULT_ADMIN_EMAIL,
      passwordHash: hashPassword(DEFAULT_ADMIN_PASSWORD),
      role: 'admin'
    });
  } catch (error) {
    if (error && error.code === 11000) return User.findOne({ email: DEFAULT_ADMIN_EMAIL });
    throw error;
  }
}

function extractAuthToken(req) {
  const header = req.headers.authorization || '';
  if (header.toLowerCase().startsWith('bearer ')) return header.slice(7).trim();
  if (req.query && typeof req.query.token === 'string' && req.query.token) return req.query.token.trim();
  return '';
}

async function requireAuth(req, res, next) {
  try {
    const token = extractAuthToken(req);
    const payload = verifySessionToken(token);
    if (!payload) {
      return res.status(401).json({ success: false, error: 'Authentication required' });
    }
    const user = await User.findById(payload.sub);
    if (!user || (user.tokenVersion || 0) !== payload.tv) {
      return res.status(401).json({ success: false, error: 'Session expired or revoked' });
    }
    if (isAccountExpired(user)) {
      return res.status(401).json({ success: false, error: 'Account access has expired' });
    }
    req.user = user;
    return next();
  } catch (error) {
    console.error('Auth middleware error:', error);
    return res.status(500).json({ success: false, error: 'Authentication check failed' });
  }
}

function requireAdmin(req, res, next) {
  if (!req.user || req.user.role !== 'admin') {
    return res.status(403).json({ success: false, error: 'Administrator access required' });
  }
  return next();
}

function tokenStatus(token) {
  if (token.revokedAt) return 'revoked';
  if (token.usedAt) return 'used';
  if (token.expiresAt && new Date(token.expiresAt).getTime() < Date.now()) return 'expired';
  return 'active';
}

function serializeAccessToken(token) {
  const expiresAt = token.expiresAt || null;
  return {
    id: String(token._id),
    role: token.role,
    label: token.label || '',
    status: tokenStatus(token),
    neverExpires: !expiresAt,
    createdByEmail: token.createdByEmail || '',
    expiresAt,
    usedAt: token.usedAt,
    usedByEmail: token.usedByEmail || '',
    revokedAt: token.revokedAt,
    createdAt: token.createdAt
  };
}

const MAX_EXPIRY_HOURS = 8760; // one year

function hasExpiryInput(body) {
  if (!body || typeof body !== 'object') return false;
  return Object.prototype.hasOwnProperty.call(body, 'neverExpires') ||
    Object.prototype.hasOwnProperty.call(body, 'expiresAt') ||
    Object.prototype.hasOwnProperty.call(body, 'expiresInHours');
}

/**
 * Parses an expiry specification from a request body.
 * Accepts:
 *   - neverExpires: true  (or expiresAt: null, or expiresInHours: null / "never")
 *   - expiresAt: ISO date string in the future
 *   - expiresInHours: positive number of hours from now
 * Returns { ok, expiresAt, error } where expiresAt === null means never expires.
 */
function parseExpiryInput(body, options = {}) {
  const raw = body || {};
  const defaultHours = options.defaultHours === undefined ? 24 : options.defaultHours;
  const hoursRaw = raw.expiresInHours;
  const neverRequested =
    raw.neverExpires === true ||
    raw.neverExpires === 'true' ||
    raw.expiresAt === null ||
    raw.expiresInHours === null ||
    (typeof hoursRaw === 'string' && hoursRaw.trim().toLowerCase() === 'never');

  if (neverRequested) {
    return { ok: true, expiresAt: null, neverExpires: true };
  }

  if (typeof raw.expiresAt === 'string' && raw.expiresAt.trim()) {
    const parsed = new Date(raw.expiresAt);
    if (Number.isNaN(parsed.getTime())) {
      return { ok: false, error: 'Invalid expiry date' };
    }
    if (parsed.getTime() <= Date.now()) {
      return { ok: false, error: 'Expiry must be in the future' };
    }
    return { ok: true, expiresAt: parsed, neverExpires: false };
  }

  const hoursProvided = hoursRaw !== undefined && hoursRaw !== null && String(hoursRaw).trim() !== '';
  const hours = hoursProvided ? Number(hoursRaw) : defaultHours;
  if (!Number.isFinite(hours) || hours <= 0) {
    return {
      ok: false,
      error: 'Expiry must be a positive number of hours, or enable Never expires'
    };
  }
  const clamped = Math.min(MAX_EXPIRY_HOURS, Math.max(1, hours));
  return {
    ok: true,
    expiresAt: new Date(Date.now() + clamped * 60 * 60 * 1000),
    neverExpires: false
  };
}

// ==========================================
// Helpers
// ==========================================
const EVENT_CAP = 1000;
const MAX_EVENTS_PER_REQUEST = 200;

function asString(value, max = 500) {
  if (value === undefined || value === null) return '';
  return String(value).trim().slice(0, max);
}

function asNumber(value, fallback = 0) {
  const n = Number(value);
  return Number.isFinite(n) ? n : fallback;
}

function asDate(value, fallback) {
  if (!value) return fallback;
  const d = new Date(value);
  return Number.isNaN(d.getTime()) ? fallback : d;
}

function normalizeMode(value) {
  return String(value || '').trim().toUpperCase() === 'AR' ? 'AR' : 'VR';
}

function normalizeStatus(value, fallback = 'completed') {
  const s = String(value || '').trim().toLowerCase();
  return ['in_progress', 'completed', 'abandoned'].includes(s) ? s : fallback;
}

function computePercentage(score, total) {
  const t = asNumber(total);
  if (t <= 0) return 0;
  return Math.max(0, Math.min(100, Math.round((asNumber(score) / t) * 10000) / 100));
}

function generateSessionId(prefix = 'CMVR') {
  const now = new Date();
  const stamp = now.toISOString().replace(/[-:TZ.]/g, '').slice(0, 14);
  const rand = Math.floor(0x1000 + Math.random() * 0xefff).toString(16).toUpperCase();
  return `${prefix}-${stamp}-${rand}`;
}

function generateEventId() {
  return `evt-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 8)}`;
}

function normalizeCompetencies(input) {
  if (!Array.isArray(input)) return [];
  return input.slice(0, 100).map((c) => ({
    code: asString(c && c.code, 40),
    title: asString(c && c.title, 200),
    correct: Boolean(c && c.correct),
    points: asNumber(c && c.points),
    maxPoints: asNumber(c && c.maxPoints),
    note: asString(c && c.note, 1000)
  }));
}

function normalizeEvents(input) {
  if (!Array.isArray(input)) return [];
  return input
    .slice(0, MAX_EVENTS_PER_REQUEST)
    .filter((e) => e && typeof e === 'object')
    .map((e) => ({
      eventId: asString(e.eventId, 80) || generateEventId(),
      at: asDate(e.at, new Date()),
      elapsedSeconds: asNumber(e.elapsedSeconds),
      phase: asString(e.phase, 80),
      type: asString(e.type, 60) || 'event',
      severity: asString(e.severity, 30) || 'info',
      title: asString(e.title, 300),
      detail: asString(e.detail, 3000),
      points: asNumber(e.points)
    }));
}

function mergeEvents(existing, incoming) {
  const list = Array.isArray(existing) ? existing.slice() : [];
  const seen = new Set(list.map((e) => e.eventId));
  for (const evt of incoming) {
    if (!evt || !evt.eventId || seen.has(evt.eventId)) continue;
    seen.add(evt.eventId);
    list.push(evt);
  }
  if (list.length > EVENT_CAP) return list.slice(list.length - EVENT_CAP);
  return list;
}

function parsePagination(query) {
  const page = Math.max(1, parseInt(query.page, 10) || 1);
  const limit = Math.max(1, Math.min(200, parseInt(query.limit, 10) || 50));
  return { page, limit, skip: (page - 1) * limit };
}

function escapeRegex(value) {
  return String(value).replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

async function findSessionByIdentifier(identifier) {
  const id = asString(identifier, 120);
  if (!id) return null;
  let doc = await Session.findOne({ sessionId: id });
  if (!doc && mongoose.isValidObjectId(id)) doc = await Session.findById(id);
  return doc;
}

function buildCompletionFields(body, options = {}) {
  const score = Math.max(0, asNumber(body.score));
  const totalAnswered = Math.max(0, asNumber(body.totalAnswered));
  const computedPercentage = computePercentage(score, totalAnswered);
  const percentage = body.percentage !== undefined && body.percentage !== null
    ? Math.max(0, Math.min(100, asNumber(body.percentage, computedPercentage)))
    : computedPercentage;
  const passMark = Math.max(0, Math.min(1, asNumber(body.passMark, options.passMark ?? 0.7)));
  const passed = typeof body.passed === 'boolean' ? body.passed : percentage >= passMark * 100;
  const completedAt = asDate(body.completedAt, new Date());
  const startedAt = asDate(body.startedAt, undefined);
  const durationSeconds = body.durationSeconds !== undefined && body.durationSeconds !== null
    ? Math.max(0, asNumber(body.durationSeconds))
    : startedAt
      ? Math.max(0, (completedAt.getTime() - startedAt.getTime()) / 1000)
      : 0;

  return {
    status: normalizeStatus(body.status, options.status || 'completed'),
    score,
    totalAnswered,
    percentage,
    passMark,
    passed,
    completedAt,
    durationSeconds,
    outcomeSummary: asString(body.outcomeSummary, 2000),
    errorCount: Math.max(0, asNumber(body.errorCount)),
    timestamp: completedAt
  };
}

// ==========================================
// API Endpoints
// ==========================================

// ==========================================
// Authentication Routes
// ==========================================

/**
 * POST /api/auth/signup
 * Creates a dashboard account. Requires a valid, unused access token from an admin.
 */
app.post('/api/auth/signup', async (req, res) => {
  try {
    const body = req.body || {};
    const name = asString(body.name, 120);
    const email = normalizeEmail(body.email);
    const password = typeof body.password === 'string' ? body.password : '';
    const rawAccessToken = String(body.accessToken || '').trim();

    if (!isValidEmail(email)) {
      return res.status(400).json({ success: false, error: 'Enter a valid email address' });
    }
    const passwordError = validatePassword(password);
    if (passwordError) return res.status(400).json({ success: false, error: passwordError });
    if (!rawAccessToken) {
      return res.status(400).json({ success: false, error: 'An access token from an administrator is required' });
    }

    const existing = await User.findOne({ email });
    if (existing) {
      return res.status(409).json({ success: false, error: 'An account with this email already exists' });
    }

    const now = new Date();
    const tokenDoc = await AccessToken.findOne({
      tokenHash: sha256(rawAccessToken),
      usedAt: null,
      revokedAt: null,
      ...activeTokenExpiryFilter(now)
    });
    if (!tokenDoc) {
      return res.status(400).json({
        success: false,
        error: 'Invalid, expired, or already-used access token'
      });
    }

    const claimed = await AccessToken.findOneAndUpdate(
      { _id: tokenDoc._id, usedAt: null, revokedAt: null, ...activeTokenExpiryFilter(now) },
      { $set: { usedAt: new Date(), usedByEmail: email } },
      { new: true }
    );
    if (!claimed) {
      return res.status(409).json({ success: false, error: 'This access token has already been used' });
    }

    let user;
    try {
      user = await User.create({
        name: name || email.split('@')[0],
        email,
        passwordHash: hashPassword(password),
        role: claimed.role === 'admin' ? 'admin' : 'user'
      });
    } catch (error) {
      // Release the token if the account could not be created.
      await AccessToken.updateOne(
        { _id: claimed._id },
        { $set: { usedAt: null, usedByEmail: '' } }
      ).catch(() => {});
      throw error;
    }

    const token = signSessionToken(user);
    console.log(`[Auth Signup] ${user.email} (${user.role})`);
    return res.status(201).json({
      success: true,
      message: 'Account created successfully',
      token,
      user: sanitizeUser(user)
    });
  } catch (error) {
    if (error && error.code === 11000) {
      return res.status(409).json({ success: false, error: 'An account with this email already exists' });
    }
    console.error('Signup error:', error);
    return res.status(500).json({ success: false, error: 'Failed to create account' });
  }
});

/**
 * POST /api/auth/login
 * Signs in an existing dashboard user with email and password.
 */
app.post('/api/auth/login', async (req, res) => {
  try {
    const body = req.body || {};
    const email = normalizeEmail(body.email);
    const password = typeof body.password === 'string' ? body.password : '';

    if (!email || !password) {
      return res.status(400).json({ success: false, error: 'Email and password are required' });
    }

    const user = await User.findOne({ email });
    if (!user || !verifyPassword(password, user.passwordHash)) {
      return res.status(401).json({ success: false, error: 'Invalid email or password' });
    }
    if (isAccountExpired(user)) {
      return res.status(403).json({
        success: false,
        error: 'Account access has expired. Contact an administrator to extend access.'
      });
    }

    user.lastLoginAt = new Date();
    await user.save();

    const token = signSessionToken(user);
    console.log(`[Auth Login] ${user.email} (${user.role})`);
    return res.status(200).json({
      success: true,
      message: 'Signed in successfully',
      token,
      user: sanitizeUser(user)
    });
  } catch (error) {
    console.error('Login error:', error);
    return res.status(500).json({ success: false, error: 'Failed to sign in' });
  }
});

/**
 * GET /api/auth/me
 * Returns the currently authenticated user.
 */
app.get('/api/auth/me', requireAuth, (req, res) => {
  return res.status(200).json({ success: true, user: sanitizeUser(req.user) });
});

/**
 * POST /api/auth/forgot-password
 * Logs a password reset request for the administrators to review.
 */
app.post('/api/auth/forgot-password', async (req, res) => {
  try {
    const email = normalizeEmail((req.body || {}).email);
    if (!isValidEmail(email)) {
      return res.status(400).json({ success: false, error: 'Enter a valid email address' });
    }

    const user = await User.findOne({ email });
    if (user) {
      const openRequest = await PasswordReset.findOne({
        userId: user._id,
        status: { $in: ['pending', 'code_issued'] }
      });
      if (!openRequest) {
        await PasswordReset.create({ userId: user._id, email: user.email });
        console.log(`[Password Reset Requested] ${user.email}`);
      }
    }

    return res.status(200).json({
      success: true,
      message: 'Reset request submitted. Ask an administrator for your reset code.'
    });
  } catch (error) {
    console.error('Forgot password error:', error);
    return res.status(500).json({ success: false, error: 'Failed to submit reset request' });
  }
});

/**
 * POST /api/auth/reset-password
 * Completes a password reset using the code issued by an administrator.
 */
app.post('/api/auth/reset-password', async (req, res) => {
  try {
    const body = req.body || {};
    const email = normalizeEmail(body.email);
    const code = String(body.code || '').trim().toUpperCase();
    const newPassword = typeof body.newPassword === 'string' ? body.newPassword : '';

    const passwordError = validatePassword(newPassword);
    if (passwordError) return res.status(400).json({ success: false, error: passwordError });
    if (!isValidEmail(email) || !code) {
      return res.status(400).json({ success: false, error: 'Email and reset code are required' });
    }

    const user = await User.findOne({ email });
    if (!user) {
      return res.status(400).json({ success: false, error: 'Invalid or expired reset code' });
    }

    const resetRequest = await PasswordReset.findOne({
      userId: user._id,
      status: 'code_issued',
      codeExpiresAt: { $gt: new Date() }
    }).sort({ issuedAt: -1 });

    if (!resetRequest || resetRequest.codeHash !== sha256(code)) {
      return res.status(400).json({ success: false, error: 'Invalid or expired reset code' });
    }

    user.passwordHash = hashPassword(newPassword);
    user.tokenVersion = (user.tokenVersion || 0) + 1;
    await user.save();

    resetRequest.status = 'completed';
    resetRequest.codeHash = '';
    resetRequest.codeExpiresAt = null;
    resetRequest.completedAt = new Date();
    await resetRequest.save();

    console.log(`[Password Reset Completed] ${user.email}`);
    return res.status(200).json({ success: true, message: 'Password updated. You can now sign in.' });
  } catch (error) {
    console.error('Reset password error:', error);
    return res.status(500).json({ success: false, error: 'Failed to reset password' });
  }
});

// ==========================================
// Admin Routes (access tokens, users, resets)
// ==========================================

/**
 * GET /api/admin/users
 */
app.get('/api/admin/users', requireAuth, requireAdmin, async (req, res) => {
  try {
    const users = await User.find({}).sort({ createdAt: 1 }).lean();
    return res.status(200).json({
      success: true,
      data: users.map((user) => ({
        id: String(user._id),
        name: user.name || '',
        email: user.email,
        role: user.role,
        label: user.label || '',
        expiresAt: user.expiresAt || null,
        createdAt: user.createdAt,
        lastLoginAt: user.lastLoginAt
      }))
    });
  } catch (error) {
    console.error('List users error:', error);
    return res.status(500).json({ success: false, error: 'Failed to load users' });
  }
});

/**
 * PATCH /api/admin/users/:userId
 * Updates an existing account's role, label, or access expiry.
 * Body fields (all optional): role, label, neverExpires, expiresAt, expiresInHours.
 */
app.patch('/api/admin/users/:userId', requireAuth, requireAdmin, async (req, res) => {
  try {
    if (!mongoose.isValidObjectId(req.params.userId)) {
      return res.status(400).json({ success: false, error: 'Invalid user ID' });
    }
    const body = req.body || {};
    const target = await User.findById(req.params.userId);
    if (!target) return res.status(404).json({ success: false, error: 'User not found' });

    if (body.role !== undefined) {
      if (!['admin', 'user'].includes(body.role)) {
        return res.status(400).json({ success: false, error: 'Role must be admin or user' });
      }
      if (target.role === 'admin' && body.role !== 'admin') {
        if (String(target._id) === String(req.user._id)) {
          return res.status(400).json({ success: false, error: 'You cannot remove your own administrator role' });
        }
        const adminCount = await User.countDocuments({ role: 'admin' });
        if (adminCount <= 1) {
          return res.status(400).json({ success: false, error: 'At least one administrator account is required' });
        }
      }
    }

    let nextExpiresAt = target.expiresAt || null;
    if (hasExpiryInput(body)) {
      const expiry = parseExpiryInput(body, { defaultHours: 24 });
      if (!expiry.ok) return res.status(400).json({ success: false, error: expiry.error });
      nextExpiresAt = expiry.expiresAt;
    }

    if (body.role !== undefined) target.role = body.role;
    if (body.label !== undefined) target.label = asString(body.label, 120);
    target.expiresAt = nextExpiresAt;
    await target.save();

    console.log(`[Admin User Updated] ${target.email} by ${req.user.email}`);
    return res.status(200).json({ success: true, data: sanitizeUser(target) });
  } catch (error) {
    console.error('Update user error:', error);
    return res.status(500).json({ success: false, error: 'Failed to update user' });
  }
});

/**
 * GET /api/admin/tokens
 */
app.get('/api/admin/tokens', requireAuth, requireAdmin, async (req, res) => {
  try {
    const tokens = await AccessToken.find({}).sort({ createdAt: -1 }).limit(200).lean();
    return res.status(200).json({ success: true, data: tokens.map(serializeAccessToken) });
  } catch (error) {
    console.error('List access tokens error:', error);
    return res.status(500).json({ success: false, error: 'Failed to load access tokens' });
  }
});

/**
 * POST /api/admin/tokens
 * Generates a single-use access token. The raw token is returned once.
 */
app.post('/api/admin/tokens', requireAuth, requireAdmin, async (req, res) => {
  try {
    const body = req.body || {};
    const role = body.role === 'admin' ? 'admin' : 'user';
    const label = asString(body.label, 120);
    const expiry = parseExpiryInput(body, { defaultHours: 24 });
    if (!expiry.ok) {
      return res.status(400).json({ success: false, error: expiry.error });
    }
    const rawToken = generateAccessToken();

    const tokenDoc = await AccessToken.create({
      tokenHash: sha256(rawToken),
      role,
      label,
      createdBy: req.user._id,
      createdByEmail: req.user.email,
      expiresAt: expiry.expiresAt
    });

    const expiryDescription = expiry.expiresAt ? `expires ${expiry.expiresAt.toISOString()}` : 'never expires';
    console.log(`[Access Token Issued] ${role} token by ${req.user.email} (${expiryDescription})`);
    return res.status(201).json({
      success: true,
      message: 'Access token generated. Copy it now - it will not be shown again.',
      accessToken: rawToken,
      data: serializeAccessToken(tokenDoc)
    });
  } catch (error) {
    console.error('Create access token error:', error);
    return res.status(500).json({ success: false, error: 'Failed to generate access token' });
  }
});

/**
 * DELETE /api/admin/tokens/:tokenId
 * Revokes an access token so it can no longer be used for signup.
 */
app.delete('/api/admin/tokens/:tokenId', requireAuth, requireAdmin, async (req, res) => {
  try {
    if (!mongoose.isValidObjectId(req.params.tokenId)) {
      return res.status(400).json({ success: false, error: 'Invalid token ID' });
    }
    const updated = await AccessToken.findByIdAndUpdate(
      req.params.tokenId,
      { $set: { revokedAt: new Date() } },
      { new: true }
    );
    if (!updated) return res.status(404).json({ success: false, error: 'Access token not found' });
    return res.status(200).json({ success: true, data: serializeAccessToken(updated) });
  } catch (error) {
    console.error('Revoke access token error:', error);
    return res.status(500).json({ success: false, error: 'Failed to revoke access token' });
  }
});

/**
 * PATCH /api/admin/tokens/:tokenId
 * Updates an existing access token's role, label, or expiry.
 * Body fields (all optional): role, label, neverExpires, expiresAt, expiresInHours.
 */
app.patch('/api/admin/tokens/:tokenId', requireAuth, requireAdmin, async (req, res) => {
  try {
    if (!mongoose.isValidObjectId(req.params.tokenId)) {
      return res.status(400).json({ success: false, error: 'Invalid token ID' });
    }
    const tokenDoc = await AccessToken.findById(req.params.tokenId);
    if (!tokenDoc) return res.status(404).json({ success: false, error: 'Access token not found' });

    const body = req.body || {};
    if (body.role !== undefined && !['admin', 'user'].includes(body.role)) {
      return res.status(400).json({ success: false, error: 'Role must be admin or user' });
    }

    if (body.role !== undefined) tokenDoc.role = body.role;
    if (body.label !== undefined) tokenDoc.label = asString(body.label, 120);
    if (hasExpiryInput(body)) {
      const expiry = parseExpiryInput(body, { defaultHours: 24 });
      if (!expiry.ok) return res.status(400).json({ success: false, error: expiry.error });
      tokenDoc.expiresAt = expiry.expiresAt;
    }
    await tokenDoc.save();

    console.log(`[Access Token Updated] ${tokenDoc._id} by ${req.user.email}`);
    return res.status(200).json({ success: true, data: serializeAccessToken(tokenDoc) });
  } catch (error) {
    console.error('Update access token error:', error);
    return res.status(500).json({ success: false, error: 'Failed to update access token' });
  }
});

/**
 * GET /api/admin/password-resets
 */
app.get('/api/admin/password-resets', requireAuth, requireAdmin, async (req, res) => {
  try {
    const requests = await PasswordReset.find({}).sort({ requestedAt: -1 }).limit(100).lean();
    const userIds = Array.from(new Set(requests.map((item) => String(item.userId))));
    const users = await User.find({ _id: { $in: userIds } }).select('name email').lean();
    const userMap = new Map(users.map((user) => [String(user._id), user]));
    return res.status(200).json({
      success: true,
      data: requests.map((item) => ({
        id: String(item._id),
        userId: String(item.userId),
        name: (userMap.get(String(item.userId)) || {}).name || '',
        email: item.email,
        status: item.status,
        requestedAt: item.requestedAt,
        issuedAt: item.issuedAt,
        codeExpiresAt: item.codeExpiresAt,
        completedAt: item.completedAt
      }))
    });
  } catch (error) {
    console.error('List password resets error:', error);
    return res.status(500).json({ success: false, error: 'Failed to load reset requests' });
  }
});

/**
 * POST /api/admin/password-resets/:requestId/code
 * Issues a one-time reset code for the user. Returned once to the admin.
 */
app.post('/api/admin/password-resets/:requestId/code', requireAuth, requireAdmin, async (req, res) => {
  try {
    if (!mongoose.isValidObjectId(req.params.requestId)) {
      return res.status(400).json({ success: false, error: 'Invalid reset request ID' });
    }
    const request = await PasswordReset.findById(req.params.requestId);
    if (!request) return res.status(404).json({ success: false, error: 'Reset request not found' });
    if (request.status === 'completed') {
      return res.status(400).json({ success: false, error: 'This reset request is already completed' });
    }

    const code = generateResetCode();
    request.codeHash = sha256(code);
    request.codeExpiresAt = new Date(Date.now() + RESET_CODE_TTL_MS);
    request.status = 'code_issued';
    request.issuedBy = req.user._id;
    request.issuedAt = new Date();
    await request.save();

    console.log(`[Reset Code Issued] ${request.email} by ${req.user.email}`);
    return res.status(200).json({
      success: true,
      message: 'Reset code generated. Share it with the user - it expires in 30 minutes.',
      code,
      data: {
        id: String(request._id),
        email: request.email,
        status: request.status,
        codeExpiresAt: request.codeExpiresAt
      }
    });
  } catch (error) {
    console.error('Issue reset code error:', error);
    return res.status(500).json({ success: false, error: 'Failed to generate reset code' });
  }
});

/**
 * GET /health
 * Returns service status, database connectivity, and uptime.
 * On serverless hosts this also warms the cached MongoDB connection.
 */
app.get('/health', async (req, res) => {
  if (mongoose.connection.readyState === 0) {
    try {
      await Promise.race([
        connectDb(),
        new Promise((resolve, reject) => {
          const timer = setTimeout(() => reject(new Error('connection timeout')), 5000);
          timer.unref && timer.unref();
        })
      ]);
    } catch (error) {
      console.error('Health check MongoDB connection failed:', error.message);
    }
  }

  const dbStates = ['disconnected', 'connected', 'connecting', 'disconnecting'];
  const currentDbState = dbStates[mongoose.connection.readyState] || 'unknown';

  res.status(200).json({
    status: 'ok',
    message: 'CoalMineVR Backend Service is healthy and operational',
    database: currentDbState,
    uptime: `${Math.floor(process.uptime())}s`,
    timestamp: new Date().toISOString()
  });
});

// The same offline payload can be delivered repeatedly. A late start does not
// reopen a session, and a repeated end keeps the original completion time.
app.post('/api/training-sessions', async (req, res) => {
  const { sessionId, traineeId, startedAt, completedAt } = req.body || {};
  const id = asString(sessionId, 120);
  const trainee = asString(traineeId, 120);
  const start = asDate(startedAt);
  const end = asDate(completedAt);
  if (!id.startsWith('CMVR-TRAINING-') || !trainee || !start ||
      (completedAt && (!end || end < start))) {
    return res.status(400).json({ success: false, error: 'Invalid training session' });
  }

  const identity = { sessionId: id, traineeId: trainee, trainingSession: true };
  try {
    await Session.updateOne(identity, {
      $setOnInsert: {
        ...identity, startedAt: start, timestamp: start, mode: 'AR / VR',
        scenario: 'TRAINING', scenarioTitle: 'Training session', status: 'in_progress'
      }
    }, { upsert: true, runValidators: true });

    if (end) {
      await Session.updateOne({ ...identity, status: 'in_progress' }, {
        $set: {
          status: 'completed', completedAt: end, timestamp: end,
          durationSeconds: (end - start) / 1000
        }
      }, { runValidators: true });
    }
    return res.json({ success: true, sessionId: id });
  } catch (error) {
    if (error.code === 11000) {
      // Parallel replays may race to insert the same identity. Retry when the
      // winning record belongs to this trainee; otherwise reject the collision.
      const exists = await Session.exists(identity);
      return res.status(exists ? 503 : 409).json({ success: false, error: 'Session ID already exists' });
    }
    console.error('Error saving training session:', error);
    return res.status(500).json({ success: false, error: 'Failed to save training session' });
  }
});

async function attachTrainingAttempts(rows, full = false) {
  const ids = rows.filter(row => row.trainingSession).map(row => row.sessionId);
  if (!ids.length) return rows;
  let query = Session.find({ trainingSessionId: { $in: ids } }).sort({ startedAt: 1, sessionId: 1 });
  if (!full) query = query.select('trainingSessionId sessionId scenario scenarioTitle mode status score totalAnswered percentage passed passMark durationSeconds startedAt');
  const groups = new Map(ids.map(id => [id, []]));
  for (const attempt of await query.lean()) groups.get(attempt.trainingSessionId).push(attempt);
  return rows.map(row => {
    if (!row.trainingSession) return row;
    const attempts = groups.get(row.sessionId);
    const completed = attempts.filter(attempt => attempt.status === 'completed');
    const score = completed.reduce((sum, attempt) => sum + attempt.score, 0);
    const totalAnswered = completed.reduce((sum, attempt) => sum + attempt.totalAnswered, 0);
    const modes = new Set(attempts.map(attempt => attempt.mode));
    return {
      ...row, attempts, score, totalAnswered, percentage: computePercentage(score, totalAnswered),
      mode: modes.size === 1 ? attempts[0].mode : 'AR / VR',
      durationSeconds: row.status === 'in_progress'
        ? Math.max(0, (Date.now() - new Date(row.startedAt)) / 1000) : row.durationSeconds
    };
  });
}

/**
 * POST /api/sessions/start
 * Creates (or reuses) an in-progress session. Idempotent by sessionId.
 */
app.post('/api/sessions/start', async (req, res) => {
  try {
    const body = req.body || {};
    const sessionId = asString(body.sessionId, 120) || generateSessionId();
    if (sessionId.startsWith('CMVR-TRAINING-')) return res.status(400).json({ success: false, error: 'Invalid drill ID' });
    const startedAt = asDate(body.startedAt || body.timestamp, new Date());
    const traineeId = asString(body.traineeId, 120);
    if (!traineeId) {
      return res.status(400).json({
        success: false,
        error: 'Validation Error',
        details: ['traineeId is required']
      });
    }

    const trainingSessionId = asString(body.trainingSessionId, 120);
    if (trainingSessionId && !await Session.exists({ sessionId: trainingSessionId, traineeId, trainingSession: true })) {
      // Keep the offline queue intact while the parent start is replayed.
      return res.status(503).json({ success: false, error: 'Training session not available yet' });
    }

    const update = {
      $setOnInsert: {
        sessionId,
        traineeId,
        ...(trainingSessionId ? { trainingSessionId } : {}),
        mode: normalizeMode(body.mode),
        scenario: asString(body.scenario, 120) || 'UNKNOWN',
        scenarioTitle: asString(body.scenarioTitle, 300),
        status: 'in_progress',
        score: 0,
        totalAnswered: 0,
        percentage: 0,
        passMark: Math.max(0, Math.min(1, asNumber(body.passMark, 0.7))),
        passed: false,
        startedAt,
        timestamp: startedAt,
        deviceModel: asString(body.deviceModel, 200) || 'Unknown Device',
        deviceOs: asString(body.deviceOs, 120),
        appVersion: asString(body.appVersion, 60),
        controlMode: asString(body.controlMode, 60),
        competencies: [],
        events: [],
        outcomeSummary: '',
        errorCount: 0,
        legacy: false
      }
    };

    let saved;
    try {
      saved = await Session.findOneAndUpdate({ sessionId }, update, {
        upsert: true,
        new: true,
        setDefaultsOnInsert: true,
        runValidators: true
      });
    } catch (err) {
      // Two clients started the same id at once: fall back to the existing document.
      if (err && err.code === 11000) saved = await Session.findOne({ sessionId });
      else throw err;
    }

    console.log(`[Session Started] ${sessionId} | ${saved.traineeId} | ${saved.mode} | ${saved.scenario}`);

    return res.status(201).json({
      success: true,
      message: 'Training session started',
      data: saved
    });
  } catch (error) {
    console.error('Error starting session:', error);
    return res.status(500).json({
      success: false,
      error: 'Internal Server Error',
      message: 'Failed to start session'
    });
  }
});

/**
 * POST /api/sessions/:sessionId/events
 * Appends a batch of telemetry events. Deduplicates by eventId.
 */
app.post('/api/sessions/:sessionId/events', async (req, res) => {
  try {
    const sessionId = asString(req.params.sessionId, 120);
    if (!sessionId || sessionId.startsWith('CMVR-TRAINING-')) {
      return res.status(400).json({ success: false, error: 'Valid drill ID is required' });
    }

    const rawList = Array.isArray(req.body) ? req.body : req.body && req.body.events;
    const incoming = normalizeEvents(rawList);

    let doc = await Session.findOne({ sessionId });
    if (!doc) {
      // The start payload may still be queued offline. Create a stub so events are not lost.
      doc = new Session({
        sessionId,
        traineeId: 'UNKNOWN',
        mode: 'VR',
        scenario: 'UNKNOWN',
        status: 'in_progress',
        startedAt: new Date(),
        timestamp: new Date()
      });
    }

    const before = doc.events.length;
    doc.events = mergeEvents(doc.events, incoming);
    await doc.save();

    const added = doc.events.length - Math.min(before, doc.events.length);

    return res.status(200).json({
      success: true,
      added,
      total: doc.events.length,
      data: doc
    });
  } catch (error) {
    console.error('Error appending session events:', error);
    return res.status(500).json({
      success: false,
      error: 'Internal Server Error',
      message: 'Failed to record session events'
    });
  }
});

/**
 * POST /api/sessions/:sessionId/complete
 * Saves the final result, competencies and any remaining events. Upsert + idempotent.
 */
app.post('/api/sessions/:sessionId/complete', async (req, res) => {
  try {
    const sessionId = asString(req.params.sessionId, 120);
    if (!sessionId || sessionId.startsWith('CMVR-TRAINING-')) {
      return res.status(400).json({ success: false, error: 'Valid drill ID is required' });
    }

    const body = req.body || {};
    const traineeId = asString(body.traineeId, 120);
    const completion = buildCompletionFields(body);

    let doc = await Session.findOne({ sessionId });
    if (!doc) {
      doc = new Session({
        sessionId,
        traineeId: traineeId || 'UNKNOWN',
        mode: normalizeMode(body.mode),
        scenario: asString(body.scenario, 120) || 'UNKNOWN',
        scenarioTitle: asString(body.scenarioTitle, 300),
        startedAt: asDate(body.startedAt, completion.completedAt),
        timestamp: completion.timestamp
      });
    }

    if (traineeId) doc.traineeId = traineeId;
    if (body.mode) doc.mode = normalizeMode(body.mode);
    if (body.scenario) doc.scenario = asString(body.scenario, 120);
    if (body.scenarioTitle) doc.scenarioTitle = asString(body.scenarioTitle, 300);
    if (body.deviceModel) doc.deviceModel = asString(body.deviceModel, 200);
    if (body.deviceOs) doc.deviceOs = asString(body.deviceOs, 120);
    if (body.appVersion) doc.appVersion = asString(body.appVersion, 60);
    if (body.controlMode) doc.controlMode = asString(body.controlMode, 60);
    if (body.startedAt) doc.startedAt = asDate(body.startedAt, doc.startedAt);

    doc.status = completion.status;
    doc.score = completion.score;
    doc.totalAnswered = completion.totalAnswered;
    doc.percentage = completion.percentage;
    doc.passMark = completion.passMark;
    doc.passed = completion.passed;
    doc.completedAt = completion.completedAt;
    doc.durationSeconds = completion.durationSeconds;
    if (completion.outcomeSummary) doc.outcomeSummary = completion.outcomeSummary;
    doc.errorCount = completion.errorCount;
    doc.timestamp = completion.timestamp;
    if (Array.isArray(body.competencies)) doc.competencies = normalizeCompetencies(body.competencies);
    doc.events = mergeEvents(doc.events, normalizeEvents(body.events));

    const saved = await doc.save();

    console.log(
      `[Session Completed] ${sessionId} | ${saved.traineeId} | ${saved.mode}/${saved.scenario} | ` +
        `${saved.score}/${saved.totalAnswered} (${saved.percentage}%) | ${saved.passed ? 'PASS' : 'FAIL'}`
    );

    return res.status(200).json({
      success: true,
      message: 'Training session recorded successfully',
      data: saved
    });
  } catch (error) {
    if (error.name === 'ValidationError') {
      const validationErrors = Object.values(error.errors).map((err) => err.message);
      return res.status(400).json({
        success: false,
        error: 'Validation Error',
        details: validationErrors
      });
    }
    console.error('Error completing session:', error);
    return res.status(500).json({
      success: false,
      error: 'Internal Server Error',
      message: 'Failed to complete session'
    });
  }
});

/**
 * POST /api/sessions/:sessionId/abandon
 * Marks a session as abandoned while preserving partial telemetry.
 */
app.post('/api/sessions/:sessionId/abandon', async (req, res) => {
  try {
    const sessionId = asString(req.params.sessionId, 120);
    if (!sessionId || sessionId.startsWith('CMVR-TRAINING-')) {
      return res.status(400).json({ success: false, error: 'Valid drill ID is required' });
    }

    const body = req.body || {};
    const completion = buildCompletionFields(body, { status: 'abandoned' });

    let doc = await Session.findOne({ sessionId });
    if (!doc) {
      doc = new Session({
        sessionId,
        traineeId: asString(body.traineeId, 120) || 'UNKNOWN',
        mode: normalizeMode(body.mode),
        scenario: asString(body.scenario, 120) || 'UNKNOWN',
        scenarioTitle: asString(body.scenarioTitle, 300),
        startedAt: asDate(body.startedAt, completion.completedAt),
        timestamp: completion.timestamp
      });
    }

    if (body.traineeId) doc.traineeId = asString(body.traineeId, 120);
    if (body.mode) doc.mode = normalizeMode(body.mode);
    if (body.scenario) doc.scenario = asString(body.scenario, 120);
    if (body.scenarioTitle) doc.scenarioTitle = asString(body.scenarioTitle, 300);
    if (body.deviceModel) doc.deviceModel = asString(body.deviceModel, 200);
    if (body.controlMode) doc.controlMode = asString(body.controlMode, 60);
    if (body.startedAt) doc.startedAt = asDate(body.startedAt, doc.startedAt);

    doc.status = 'abandoned';
    doc.score = completion.score;
    doc.totalAnswered = completion.totalAnswered;
    doc.percentage = completion.percentage;
    doc.passMark = completion.passMark;
    doc.passed = false;
    doc.completedAt = completion.completedAt;
    doc.durationSeconds = completion.durationSeconds;
    doc.outcomeSummary = completion.outcomeSummary || 'Session abandoned before completion.';
    doc.errorCount = completion.errorCount;
    doc.timestamp = completion.timestamp;
    if (Array.isArray(body.competencies)) doc.competencies = normalizeCompetencies(body.competencies);
    doc.events = mergeEvents(doc.events, normalizeEvents(body.events));

    const saved = await doc.save();
    console.log(`[Session Abandoned] ${sessionId} | ${saved.traineeId} | ${saved.outcomeSummary}`);

    return res.status(200).json({
      success: true,
      message: 'Training session marked as abandoned',
      data: saved
    });
  } catch (error) {
    console.error('Error abandoning session:', error);
    return res.status(500).json({
      success: false,
      error: 'Internal Server Error',
      message: 'Failed to abandon session'
    });
  }
});

/**
 * GET /api/sessions
 * Paginated / filterable session list for the dashboard.
 */
app.get('/api/sessions', requireAuth, async (req, res) => {
  try {
    const { page, limit, skip } = parsePagination(req.query);
    const query = { trainingSessionId: { $exists: false } };

    if (req.query.traineeId) query.traineeId = new RegExp(escapeRegex(req.query.traineeId), 'i');
    const drillFilter = {};
    if (req.query.mode) drillFilter.mode = String(req.query.mode).toUpperCase();
    if (req.query.scenario) drillFilter.scenario = String(req.query.scenario);
    if (Object.keys(drillFilter).length) {
      const parentIds = await Session.distinct('trainingSessionId', drillFilter);
      query.$and = [{ $or: [drillFilter, { sessionId: { $in: parentIds } }] }];
    }
    if (req.query.status) query.status = String(req.query.status);

    if (req.query.from || req.query.to) {
      query.timestamp = {};
      if (req.query.from) {
        const from = asDate(req.query.from, undefined);
        if (from) query.timestamp.$gte = from;
      }
      if (req.query.to) {
        const to = asDate(req.query.to, undefined);
        if (to) query.timestamp.$lte = to;
      }
      if (Object.keys(query.timestamp).length === 0) delete query.timestamp;
    }

    if (req.query.search) {
      const rx = new RegExp(escapeRegex(req.query.search), 'i');
      query.$or = [{ sessionId: rx }, { traineeId: rx }, { deviceModel: rx }, { scenario: rx }];
    }

    const [data, total] = await Promise.all([
      Session.find(query)
        .select('-events -competencies')
        .sort({ timestamp: -1 })
        .skip(skip)
        .limit(limit)
        .lean(),
      Session.countDocuments(query)
    ]);

    return res.status(200).json({
      success: true,
      count: data.length,
      total,
      page,
      limit,
      pages: Math.max(1, Math.ceil(total / limit)),
      data: await attachTrainingAttempts(data)
    });
  } catch (error) {
    console.error('Error fetching sessions:', error);
    return res.status(500).json({
      success: false,
      error: 'Internal Server Error',
      message: 'Failed to retrieve sessions'
    });
  }
});

/**
 * GET /api/sessions/:sessionId
 * Full session detail (also accepts a Mongo _id for legacy records).
 */
app.get('/api/sessions/:sessionId', requireAuth, async (req, res) => {
  try {
    const doc = await findSessionByIdentifier(req.params.sessionId);
    if (!doc) {
      return res.status(404).json({ success: false, error: 'Session not found' });
    }
    const [data] = await attachTrainingAttempts([doc.toObject()], true);
    return res.status(200).json({ success: true, data });
  } catch (error) {
    console.error('Error fetching session detail:', error);
    return res.status(500).json({
      success: false,
      error: 'Internal Server Error',
      message: 'Failed to retrieve session detail'
    });
  }
});

/**
 * GET /api/sessions/:sessionId/report.pdf
 * Downloads the detailed PDF report for a session.
 */
app.get('/api/sessions/:sessionId/report.pdf', requireAuth, async (req, res) => {
  try {
    const doc = await findSessionByIdentifier(req.params.sessionId);
    if (!doc) {
      return res.status(404).json({ success: false, error: 'Session not found' });
    }

    const [session] = await attachTrainingAttempts([doc.toObject()], true);
    const safeName = String(session.sessionId || session._id || 'session').replace(/[^A-Za-z0-9._-]/g, '_');

    // Buffer the PDF before sending. Serverless platforms (Vercel) can truncate
    // streamed responses, and buffering also lets Content-Length be set.
    const pdfStream = new PassThrough();
    const chunks = [];
    pdfStream.on('data', (chunk) => chunks.push(chunk));
    pdfStream.on('end', () => {
      const buffer = Buffer.concat(chunks);
      res.setHeader('Content-Type', 'application/pdf');
      res.setHeader('Content-Disposition', `attachment; filename="CoalMineVR-${safeName}.pdf"`);
      res.setHeader('Content-Length', buffer.length);
      res.setHeader('Cache-Control', 'no-store');
      res.send(buffer);
    });
    pdfStream.on('error', (err) => {
      console.error('Error generating PDF report:', err);
      if (!res.headersSent) {
        res.status(500).json({ success: false, error: 'Failed to generate report' });
      } else {
        res.end();
      }
    });

    buildSessionReport(session, pdfStream);

    console.log(`[Report Generated] ${safeName}`);
  } catch (error) {
    console.error('Error generating PDF report:', error);
    if (!res.headersSent) {
      return res.status(500).json({
        success: false,
        error: 'Internal Server Error',
        message: 'Failed to generate session report'
      });
    }
    return res.end();
  }
});

/**
 * GET /api/dashboard/results
 * Legacy dashboard endpoint: returns newest-first sessions in a flat array.
 */
app.get('/api/dashboard/results', requireAuth, async (req, res) => {
  try {
    const sessions = await Session.find({ trainingSessionId: { $exists: false } })
      .select('-events -competencies')
      .sort({ timestamp: -1 })
      .limit(1000)
      .lean();

    return res.status(200).json({
      success: true,
      count: sessions.length,
      data: await attachTrainingAttempts(sessions)
    });
  } catch (error) {
    console.error('Error fetching dashboard results:', error);
    return res.status(500).json({
      success: false,
      error: 'Internal Server Error',
      message: 'Failed to retrieve dashboard results'
    });
  }
});

/**
 * POST /api/sessions
 * Legacy ingestion endpoint used by older APK builds that only send the final score.
 */
app.post('/api/sessions', async (req, res) => {
  try {
    const body = req.body || {};
    const traineeId = asString(body.traineeId, 120);
    if (!traineeId) {
      return res.status(400).json({
        success: false,
        error: 'Validation Error',
        details: ['traineeId is required']
      });
    }

    const sessionId = asString(body.sessionId, 120) || generateSessionId('LEGACY');
    if (sessionId.startsWith('CMVR-TRAINING-')) return res.status(400).json({ success: false, error: 'Invalid drill ID' });
    const completion = buildCompletionFields(body, { passMark: 0.7 });
    const when = asDate(body.timestamp, completion.completedAt);

    const doc = new Session({
      sessionId,
      traineeId,
      mode: normalizeMode(body.mode),
      scenario: asString(body.scenario, 120) || 'LEGACY_CLIENT',
      scenarioTitle: asString(body.scenarioTitle, 300) || 'Legacy client submission',
      status: 'completed',
      score: completion.score,
      totalAnswered: completion.totalAnswered,
      percentage: completion.percentage,
      passMark: completion.passMark,
      passed: completion.passed,
      startedAt: when,
      completedAt: when,
      durationSeconds: completion.durationSeconds,
      deviceModel: asString(body.deviceModel, 200) || 'Unknown Device',
      deviceOs: asString(body.deviceOs, 120),
      appVersion: asString(body.appVersion, 60),
      controlMode: asString(body.controlMode, 60),
      competencies: normalizeCompetencies(body.competencies),
      events: normalizeEvents(body.events),
      outcomeSummary: asString(body.outcomeSummary, 2000) || 'Legacy score-only submission.',
      errorCount: Math.max(0, asNumber(body.errorCount)),
      legacy: true,
      timestamp: when
    });

    const saved = await doc.save();
    console.log(
      `[Legacy Session Saved] ${saved.sessionId} | ${saved.traineeId} | ${saved.mode} | ` +
        `${saved.score}/${saved.totalAnswered}`
    );

    return res.status(201).json({
      success: true,
      message: 'Training session recorded successfully',
      data: saved
    });
  } catch (error) {
    if (error.name === 'ValidationError') {
      const validationErrors = Object.values(error.errors).map((err) => err.message);
      return res.status(400).json({
        success: false,
        error: 'Validation Error',
        details: validationErrors
      });
    }
    console.error('Error saving legacy session:', error);
    return res.status(500).json({
      success: false,
      error: 'Internal Server Error',
      message: 'Failed to record session'
    });
  }
});

// 404 Handler for undefined routes
app.use((req, res) => {
  res.status(404).json({
    success: false,
    error: 'Route not found'
  });
});

// ==========================================
// Database Connection & Server Start
// ==========================================
async function startServer() {
  try {
    console.log('Connecting to MongoDB...');
    await connectDb();
    console.log(` MongoDB connected successfully (database: ${MONGODB_DB}).`);

    app.listen(PORT, () => {
      console.log(`===============================================`);
      console.log(` CoalMineVR Trainer Dashboard API Server`);
      console.log(` Server URL : http://localhost:${PORT}`);
      console.log(` Health Check: http://localhost:${PORT}/health`);
      console.log(` Sessions    : http://localhost:${PORT}/api/sessions`);
      console.log(` Dashboard   : http://localhost:${PORT}/api/dashboard/results`);
      console.log(` PDF Reports : http://localhost:${PORT}/api/sessions/:sessionId/report.pdf`);
      console.log(`===============================================`);
    });
  } catch (error) {
    console.error('❌ Failed to connect to MongoDB:', error.message);
    if (process.env.VERCEL) {
      // On Vercel, process.exit() kills the whole function and every route then
      // returns an opaque 500 FUNCTION_INVOCATION_FAILED. Keep the process alive
      // so /health reports "disconnected" and data routes return a clear 503.
      console.error('Continuing without MongoDB. /health will report the degraded state.');
    } else {
      console.error('Make sure MongoDB is running locally or check your MONGODB_URI in the .env file.');
      process.exit(1);
    }
  }
}

// Graceful shutdown handling
process.on('SIGINT', async () => {
  console.log('\nShutting down server...');
  await mongoose.connection.close();
  console.log('MongoDB connection closed. Process terminated.');
  process.exit(0);
});

// Local / Render / Railway: start listening directly.
// Vercel: detects this file as the Express app and invokes the exported app.
if (require.main === module) {
  startServer();
}

module.exports = app;
module.exports.connectDb = connectDb;
