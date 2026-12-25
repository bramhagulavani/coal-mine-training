import React, { useCallback, useEffect, useMemo, useState } from 'react';
import axios from 'axios';
import {
  X,
  KeyRound,
  Copy,
  Check,
  Trash2,
  Users,
  ShieldCheck,
  ShieldAlert,
  Loader2,
  AlertTriangle,
  Clock,
  RefreshCw,
  Plus,
  CheckCircle2,
  Mail,
  UserCog,
  Pencil,
} from 'lucide-react';

const STATUS_STYLES = {
  active: 'bg-emerald-950/60 text-[#4ADE80] border-emerald-700/50',
  used: 'bg-slate-800/70 text-slate-300 border-slate-600/60',
  expired: 'bg-amber-950/50 text-[#FFD966] border-amber-700/50',
  revoked: 'bg-red-950/50 text-[#F87171] border-red-700/50',
};

const RESET_STATUS_STYLES = {
  pending: 'bg-amber-950/50 text-[#FFD966] border-amber-700/50',
  code_issued: 'bg-cyan-950/50 text-[#38BDF8] border-cyan-700/50',
  completed: 'bg-emerald-950/60 text-[#4ADE80] border-emerald-700/50',
};

const MAX_EXPIRY_HOURS = 8760;

const INPUT_CLASS =
  'w-full bg-[#181d2a] border border-[#2b3548] rounded-md px-3 py-2.5 text-xs font-mono text-slate-100 placeholder-slate-500 focus:outline-none focus:border-[#FFD966]';

function formatDateTime(value) {
  if (!value) return '—';
  const d = new Date(value);
  if (Number.isNaN(d.getTime())) return '—';
  return new Intl.DateTimeFormat('en-US', {
    month: 'short',
    day: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
    hour12: true,
  }).format(d);
}

// Returns a human readable remaining-time string, or null when there is no expiry.
function formatRemainingTime(expiresAt, now = Date.now()) {
  if (!expiresAt) return null;
  const target = new Date(expiresAt).getTime();
  if (Number.isNaN(target)) return null;
  const ms = target - now;
  if (ms <= 0) return 'Expired';
  const totalMinutes = Math.floor(ms / 60000);
  if (totalMinutes < 1) return '<1m left';
  if (totalMinutes < 60) return `${totalMinutes}m left`;
  const hours = Math.floor(totalMinutes / 60);
  if (hours < 48) return `${hours}h ${totalMinutes % 60}m left`;
  const days = Math.floor(hours / 24);
  return `${days}d ${hours % 24}h left`;
}

// Pre-fills the timed expiry input with the remaining hours (minimum 1).
function hoursUntil(expiresAt) {
  if (!expiresAt) return 24;
  const target = new Date(expiresAt).getTime();
  if (Number.isNaN(target)) return 24;
  const ms = target - Date.now();
  if (ms <= 0) return 24;
  return Math.max(1, Math.ceil(ms / (60 * 60 * 1000)));
}

function ExpiryBadge({ expiresAt, now }) {
  const remaining = formatRemainingTime(expiresAt, now);
  if (remaining === null) {
    return (
      <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded text-[10px] font-bold font-mono border bg-cyan-950/50 text-[#38BDF8] border-cyan-700/50">
        <Clock className="w-3 h-3" />
        NEVER EXPIRES
      </span>
    );
  }
  const expired = remaining === 'Expired';
  return (
    <span
      className={`inline-flex items-center gap-1 px-2 py-0.5 rounded text-[10px] font-bold font-mono border ${
        expired
          ? 'bg-red-950/50 text-[#F87171] border-red-700/50'
          : 'bg-[#FFD966]/10 text-[#FFD966] border-[#FFD966]/40'
      }`}
    >
      <Clock className="w-3 h-3" />
      {expired ? 'EXPIRED' : remaining.toUpperCase()}
    </span>
  );
}

function ExpiryField({ neverExpires, setNeverExpires, hours, setHours, inputClassName }) {
  return (
    <div>
      <label className="block text-[10px] uppercase font-mono tracking-widest text-slate-400 mb-1.5">
        Expires In (hours)
      </label>
      <div className="flex items-stretch gap-2">
        <input
          type="number"
          min={1}
          max={MAX_EXPIRY_HOURS}
          step={1}
          value={hours}
          disabled={neverExpires}
          onChange={(e) => setHours(e.target.value)}
          aria-label="Expires in hours"
          className={`${inputClassName} min-w-0 flex-1 transition-opacity ${
            neverExpires ? 'opacity-40 cursor-not-allowed bg-[#121622]' : ''
          }`}
        />
        <label
          className={`inline-flex items-center gap-1.5 px-2.5 rounded-md border cursor-pointer select-none text-[10px] font-mono font-bold tracking-wider transition-colors shrink-0 ${
            neverExpires
              ? 'border-[#FFD966] bg-[#FFD966]/10 text-[#FFD966]'
              : 'border-[#2b3548] bg-[#181d2a] text-slate-300 hover:border-[#FFD966]/50 hover:text-[#FFD966]'
          }`}
          title="Unrestricted access - token/account never expires"
        >
          <input
            type="checkbox"
            checked={neverExpires}
            onChange={(e) => setNeverExpires(e.target.checked)}
            className="w-3.5 h-3.5 accent-[#FFD966] cursor-pointer"
          />
          NEVER
        </label>
      </div>
    </div>
  );
}

function CopyButton({ text, label = 'Copy' }) {
  const [copied, setCopied] = useState(false);
  const copy = async () => {
    try {
      if (navigator.clipboard && window.isSecureContext) {
        await navigator.clipboard.writeText(text);
      } else {
        const el = document.createElement('textarea');
        el.value = text;
        el.style.position = 'fixed';
        el.style.opacity = '0';
        document.body.appendChild(el);
        el.select();
        document.execCommand('copy');
        document.body.removeChild(el);
      }
      setCopied(true);
      setTimeout(() => setCopied(false), 1600);
    } catch {
      setCopied(false);
    }
  };
  return (
    <button
      type="button"
      onClick={copy}
      className="inline-flex items-center gap-1.5 px-2.5 py-1.5 rounded-md border border-[#2b3548] bg-[#181d2a] text-[11px] font-mono font-semibold text-slate-200 hover:text-[#FFD966] hover:border-[#FFD966]/60 transition-colors shrink-0"
      title="Copy to clipboard"
    >
      {copied ? <Check className="w-3.5 h-3.5 text-[#4ADE80]" /> : <Copy className="w-3.5 h-3.5" />}
      {copied ? 'COPIED' : label.toUpperCase()}
    </button>
  );
}

export default function AdminAccessModal({ apiBaseUrl, token, user, onClose }) {
  const [tab, setTab] = useState('tokens'); // tokens | users | resets
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');
  const [tokens, setTokens] = useState([]);
  const [users, setUsers] = useState([]);
  const [resets, setResets] = useState([]);

  // Generate access token form
  const [role, setRole] = useState('admin');
  const [label, setLabel] = useState('');
  const [expiresInHours, setExpiresInHours] = useState(24);
  const [neverExpires, setNeverExpires] = useState(false);
  const [generating, setGenerating] = useState(false);
  const [generatedToken, setGeneratedToken] = useState('');

  // Edit token / user modal
  const [editTarget, setEditTarget] = useState(null); // { kind, id, title, subtitle }
  const [editForm, setEditForm] = useState({ role: 'user', label: '', neverExpires: false, expiresInHours: 24 });
  const [savingEdit, setSavingEdit] = useState(false);
  const [editError, setEditError] = useState('');

  // Issued password reset codes keyed by request id
  const [resetCodes, setResetCodes] = useState({});
  const [issuingId, setIssuingId] = useState('');
  const [revokingId, setRevokingId] = useState('');

  // Keeps remaining-time badges fresh while the modal is open
  const [nowTick, setNowTick] = useState(() => Date.now());

  const headers = useMemo(() => ({ Authorization: `Bearer ${token}` }), [token]);

  useEffect(() => {
    const timer = setInterval(() => setNowTick(Date.now()), 30000);
    return () => clearInterval(timer);
  }, []);

  const loadTokens = useCallback(async () => {
    const res = await axios.get(`${apiBaseUrl}/api/admin/tokens`, { headers, timeout: 10000 });
    if (res.data?.data) setTokens(res.data.data);
  }, [apiBaseUrl, headers]);

  const loadUsers = useCallback(async () => {
    const res = await axios.get(`${apiBaseUrl}/api/admin/users`, { headers, timeout: 10000 });
    if (res.data?.data) setUsers(res.data.data);
  }, [apiBaseUrl, headers]);

  const loadResets = useCallback(async () => {
    const res = await axios.get(`${apiBaseUrl}/api/admin/password-resets`, { headers, timeout: 10000 });
    if (res.data?.data) setResets(res.data.data);
  }, [apiBaseUrl, headers]);

  const loadAll = useCallback(async () => {
    setLoading(true);
    setError('');
    try {
      await Promise.all([loadTokens(), loadUsers(), loadResets()]);
    } catch (err) {
      setError(err.response?.data?.error || 'Unable to load access control data.');
    } finally {
      setLoading(false);
    }
  }, [loadTokens, loadUsers, loadResets]);

  useEffect(() => {
    loadAll();
  }, [loadAll]);

  useEffect(() => {
    const onKey = (e) => {
      if (e.key !== 'Escape') return;
      if (editTarget) {
        setEditTarget(null);
        return;
      }
      onClose();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [onClose, editTarget]);

  const openEditToken = (item) => {
    setEditError('');
    setEditTarget({
      kind: 'token',
      id: item.id,
      title: 'EDIT ACCESS TOKEN',
      subtitle: item.label || 'Untitled token',
    });
    setEditForm({
      role: item.role === 'admin' ? 'admin' : 'user',
      label: item.label || '',
      neverExpires: !item.expiresAt,
      expiresInHours: item.expiresAt ? hoursUntil(item.expiresAt) : 24,
    });
  };

  const openEditUser = (item) => {
    setEditError('');
    setEditTarget({
      kind: 'user',
      id: item.id,
      title: 'EDIT USER',
      subtitle: item.email,
    });
    setEditForm({
      role: item.role === 'admin' ? 'admin' : 'user',
      label: item.label || '',
      neverExpires: !item.expiresAt,
      expiresInHours: item.expiresAt ? hoursUntil(item.expiresAt) : 24,
    });
  };

  const handleSaveEdit = async (e) => {
    e.preventDefault();
    if (!editTarget) return;
    setEditError('');
    const payload = { role: editForm.role, label: editForm.label.trim() };
    if (editForm.neverExpires) {
      payload.neverExpires = true;
      payload.expiresAt = null;
    } else {
      const hours = Number(editForm.expiresInHours);
      if (!Number.isFinite(hours) || hours <= 0) {
        setEditError('Enter a positive number of hours, or enable Never.');
        return;
      }
      payload.expiresInHours = hours;
    }
    setSavingEdit(true);
    try {
      const path = editTarget.kind === 'token' ? 'tokens' : 'users';
      const res = await axios.patch(
        `${apiBaseUrl}/api/admin/${path}/${editTarget.id}`,
        payload,
        { headers, timeout: 10000 }
      );
      const updated = res.data?.data;
      if (updated) {
        if (editTarget.kind === 'token') {
          setTokens((prev) => prev.map((item) => (item.id === updated.id ? updated : item)));
        } else {
          setUsers((prev) => prev.map((item) => (item.id === updated.id ? updated : item)));
        }
      } else if (editTarget.kind === 'token') {
        await loadTokens();
      } else {
        await loadUsers();
      }
      setEditTarget(null);
    } catch (err) {
      setEditError(err.response?.data?.error || 'Failed to save changes.');
    } finally {
      setSavingEdit(false);
    }
  };

  const handleGenerateToken = async (e) => {
    e.preventDefault();
    setError('');
    setGeneratedToken('');
    setGenerating(true);
    try {
      const payload = { role, label: label.trim() };
      if (neverExpires) {
        payload.neverExpires = true;
        payload.expiresAt = null;
      } else {
        const hours = Number(expiresInHours);
        if (!Number.isFinite(hours) || hours <= 0) {
          setError('Expiry must be a positive number of hours, or enable Never.');
          setGenerating(false);
          return;
        }
        payload.expiresInHours = hours;
      }
      const res = await axios.post(
        `${apiBaseUrl}/api/admin/tokens`,
        payload,
        { headers, timeout: 10000 }
      );
      if (res.data?.accessToken) {
        setGeneratedToken(res.data.accessToken);
        setLabel('');
        if (res.data.data) setTokens((prev) => [res.data.data, ...prev]);
      }
    } catch (err) {
      setError(err.response?.data?.error || 'Failed to generate access token.');
    } finally {
      setGenerating(false);
    }
  };

  const handleRevoke = async (id) => {
    setError('');
    setRevokingId(id);
    try {
      await axios.delete(`${apiBaseUrl}/api/admin/tokens/${id}`, { headers, timeout: 10000 });
      await loadTokens();
    } catch (err) {
      setError(err.response?.data?.error || 'Failed to revoke access token.');
    } finally {
      setRevokingId('');
    }
  };

  const handleIssueResetCode = async (requestId) => {
    setError('');
    setIssuingId(requestId);
    try {
      const res = await axios.post(
        `${apiBaseUrl}/api/admin/password-resets/${requestId}/code`,
        {},
        { headers, timeout: 10000 }
      );
      if (res.data?.code) {
        setResetCodes((prev) => ({
          ...prev,
          [requestId]: { code: res.data.code, expiresAt: res.data.data?.codeExpiresAt },
        }));
      }
      await loadResets();
    } catch (err) {
      setError(err.response?.data?.error || 'Failed to generate reset code.');
    } finally {
      setIssuingId('');
    }
  };

  const pendingResets = resets.filter((item) => item.status !== 'completed').length;
  const activeTokens = tokens.filter((item) => item.status === 'active').length;

  return (
    <div
      className="fixed inset-0 z-50 flex items-start justify-center bg-black/80 backdrop-blur-sm p-3 sm:p-6 overflow-y-auto"
      onClick={onClose}
    >
      <div
        className="w-full max-w-6xl bg-[#0e121b] border border-[#2b3548] rounded-xl shadow-2xl overflow-hidden my-4 flex flex-col max-h-[calc(100dvh-2rem)] sm:max-h-[calc(100dvh-3rem)]"
        onClick={(e) => e.stopPropagation()}
      >
        {/* Header */}
        <div className="p-5 border-b border-[#232b3d] bg-gradient-to-r from-[#121622] via-[#141a26] to-[#121622] flex items-start justify-between gap-4 shrink-0">
          <div className="min-w-0">
            <div className="flex items-center gap-2 text-[11px] font-mono uppercase tracking-widest text-slate-400">
              <ShieldCheck className="w-3.5 h-3.5 text-[#FFD966]" />
              Admin Console
              {loading && <Loader2 className="w-3 h-3 animate-spin text-[#38BDF8]" />}
            </div>
            <h2 className="mt-1 text-lg sm:text-2xl font-black font-mono text-slate-100">
              ACCESS TOKENS &amp; ACCOUNTS
            </h2>
            <p className="text-[11px] font-mono text-slate-400 mt-1">
              Signed in as <span className="text-[#FFD966]">{user?.email || 'admin'}</span>
            </p>
          </div>

          <div className="flex items-center gap-2 shrink-0">
            <button
              type="button"
              onClick={loadAll}
              disabled={loading}
              className="w-9 h-9 flex items-center justify-center rounded-md bg-[#181d2a] border border-[#2b3548] text-slate-300 hover:text-[#FFD966] hover:border-[#FFD966]/50 transition-colors disabled:opacity-50"
              title="Refresh"
            >
              <RefreshCw className={`w-4 h-4 ${loading ? 'animate-spin' : ''}`} />
            </button>
            <button
              type="button"
              onClick={onClose}
              className="w-9 h-9 flex items-center justify-center rounded-md bg-[#181d2a] border border-[#2b3548] text-slate-400 hover:text-[#F87171] hover:border-red-700/60 transition-colors"
              aria-label="Close"
            >
              <X className="w-4 h-4" />
            </button>
          </div>
        </div>

        {/* Tabs */}
        <div className="grid grid-cols-1 sm:grid-cols-3 gap-2 px-4 sm:px-5 py-3 border-b border-[#232b3d] bg-[#0b0e14] shrink-0">
          {[
            { key: 'tokens', label: 'ACCESS TOKENS', icon: KeyRound, count: activeTokens },
            { key: 'users', label: 'USERS', icon: Users, count: users.length },
            { key: 'resets', label: 'PASSWORD RESETS', icon: ShieldAlert, count: pendingResets },
          ].map((item) => {
            const Icon = item.icon;
            const active = tab === item.key;
            return (
              <button
                key={item.key}
                type="button"
                onClick={() => setTab(item.key)}
                className={`flex items-center justify-center gap-2 px-3 py-2.5 rounded-md text-[11px] font-mono font-bold tracking-wider border transition-colors ${
                  active
                    ? 'bg-[#FFD966] text-black border-[#FFD966] shadow-md'
                    : 'text-slate-400 bg-[#121622]/60 border-transparent hover:text-slate-100 hover:bg-[#181d2a] hover:border-[#2b3548]'
                }`}
              >
                <Icon className="w-3.5 h-3.5 shrink-0" />
                <span className="truncate">{item.label}</span>
                {item.count > 0 && (
                  <span
                    className={`px-1.5 py-0.5 rounded text-[10px] leading-none ${
                      active ? 'bg-black/15 text-black' : 'bg-[#1e2538] text-slate-300'
                    }`}
                  >
                    {item.count}
                  </span>
                )}
              </button>
            );
          })}
        </div>

        <div className="p-4 sm:p-5 space-y-5 overflow-y-auto flex-1">
          {error && (
            <div className="p-3 bg-red-950/40 border border-red-700/50 rounded-md flex items-start gap-2 text-xs text-red-300 font-mono">
              <AlertTriangle className="w-4 h-4 text-[#F87171] shrink-0 mt-0.5" />
              <span>{error}</span>
            </div>
          )}

          {/* ================= ACCESS TOKENS ================= */}
          {tab === 'tokens' && (
            <>
              <form
                onSubmit={handleGenerateToken}
                className="bg-[#121622] border border-[#232b3d] rounded-xl p-4 space-y-4"
              >
                <div>
                  <h3 className="text-sm font-bold font-mono text-slate-100 flex items-center gap-2">
                    <Plus className="w-4 h-4 text-[#FFD966]" />
                    GENERATE ACCESS TOKEN
                  </h3>
                  <p className="text-[11px] font-mono text-slate-400 mt-1">
                    Issue a single-use token so a new user can sign up. Choose <span className="text-[#FFD966]">ADMIN</span>{' '}
                    to grant full dashboard + admin console access. Tick <span className="text-[#FFD966]">NEVER</span> for
                    unrestricted (non-expiring) access.
                  </p>
                </div>

                <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
                  <div>
                    <label className="block text-[10px] uppercase font-mono tracking-widest text-slate-400 mb-1.5">
                      Account Role
                    </label>
                    <select
                      value={role}
                      onChange={(e) => setRole(e.target.value)}
                      className={INPUT_CLASS}
                    >
                      <option value="admin">Admin (full access)</option>
                      <option value="user">Trainer (view only)</option>
                    </select>
                  </div>

                  <div>
                    <label className="block text-[10px] uppercase font-mono tracking-widest text-slate-400 mb-1.5">
                      Label (optional)
                    </label>
                    <input
                      type="text"
                      value={label}
                      onChange={(e) => setLabel(e.target.value)}
                      placeholder="e.g. Site Officer"
                      className={INPUT_CLASS}
                    />
                  </div>

                  <ExpiryField
                    neverExpires={neverExpires}
                    setNeverExpires={setNeverExpires}
                    hours={expiresInHours}
                    setHours={setExpiresInHours}
                    inputClassName={INPUT_CLASS}
                  />

                  <div className="flex items-end">
                    <button
                      type="submit"
                      disabled={generating}
                      className="w-full flex items-center justify-center gap-2 py-2.5 rounded-md bg-[#FFD966] hover:bg-[#ffe38a] text-black font-mono font-bold text-xs tracking-wider transition-all shadow-md active:scale-[0.99] disabled:opacity-60"
                    >
                      {generating ? <Loader2 className="w-4 h-4 animate-spin" /> : <KeyRound className="w-4 h-4" />}
                      {generating ? 'GENERATING...' : 'GENERATE'}
                    </button>
                  </div>
                </div>

                {generatedToken && (
                  <div className="p-3 rounded-lg bg-emerald-950/30 border border-emerald-700/50 space-y-2">
                    <div className="flex items-center gap-2 text-[11px] font-mono font-bold text-[#4ADE80]">
                      <CheckCircle2 className="w-4 h-4" />
                      NEW {role === 'admin' ? 'ADMIN' : 'TRAINER'} ACCESS TOKEN
                      {neverExpires && (
                        <span className="px-2 py-0.5 rounded text-[10px] font-mono font-bold border bg-cyan-950/50 text-[#38BDF8] border-cyan-700/50">
                          NEVER EXPIRES
                        </span>
                      )}
                    </div>
                    <div className="flex flex-col sm:flex-row sm:items-center gap-2">
                      <code className="flex-1 px-3 py-2 rounded-md bg-[#0b0e14] border border-[#2b3548] text-xs sm:text-sm font-mono font-bold text-[#FFD966] tracking-wider break-all select-all">
                        {generatedToken}
                      </code>
                      <CopyButton text={generatedToken} label="Copy token" />
                    </div>
                    <p className="text-[10px] font-mono text-slate-400">
                      Copy this now — the raw token is not stored and cannot be shown again. Share it securely with the
                      user for sign-up.
                    </p>
                  </div>
                )}
              </form>

              <div className="bg-[#121622] border border-[#232b3d] rounded-xl overflow-hidden">
                <div className="px-4 py-3 border-b border-[#232b3d] flex items-center justify-between gap-2">
                  <h3 className="text-xs font-bold font-mono text-slate-100 tracking-wider flex items-center gap-2">
                    <KeyRound className="w-4 h-4 text-[#FFD966]" />
                    TOKEN HISTORY
                  </h3>
                  <span className="text-[10px] font-mono text-slate-500">{tokens.length} total</span>
                </div>
                {tokens.length === 0 ? (
                  <p className="p-5 text-xs font-mono text-slate-500">
                    No access tokens generated yet. Generate one above to add a new user or admin.
                  </p>
                ) : (
                  <div className="divide-y divide-[#1e2535] max-h-72 overflow-y-auto">
                    {tokens.map((item) => (
                      <div
                        key={item.id}
                        className="px-4 py-3 flex flex-col sm:flex-row sm:items-center justify-between gap-2 hover:bg-[#181d2a]/50"
                      >
                        <div className="min-w-0">
                          <div className="flex flex-wrap items-center gap-2">
                            <span
                              className={`inline-flex items-center gap-1 px-2 py-0.5 rounded text-[10px] font-bold font-mono border ${
                                item.role === 'admin'
                                  ? 'bg-amber-950/50 text-[#FFD966] border-amber-700/50'
                                  : 'bg-cyan-950/50 text-[#38BDF8] border-cyan-700/50'
                              }`}
                            >
                              {item.role === 'admin' ? <ShieldCheck className="w-3 h-3" /> : <UserCog className="w-3 h-3" />}
                              {item.role.toUpperCase()}
                            </span>
                            <span className="text-xs font-mono font-semibold text-slate-200 truncate">
                              {item.label || 'Untitled token'}
                            </span>
                            <span
                              className={`px-2 py-0.5 rounded text-[10px] font-bold font-mono border ${STATUS_STYLES[item.status] || STATUS_STYLES.used}`}
                            >
                              {item.status.toUpperCase()}
                            </span>
                            <ExpiryBadge expiresAt={item.expiresAt} now={nowTick} />
                          </div>
                          <div className="mt-1 text-[10px] font-mono text-slate-500 flex flex-wrap items-center gap-x-3 gap-y-0.5">
                            <span className="inline-flex items-center gap-1">
                              <Clock className="w-3 h-3" />
                              {item.expiresAt ? `Expires ${formatDateTime(item.expiresAt)}` : 'No expiry — unrestricted'}
                            </span>
                            <span>Issued by {item.createdByEmail || 'admin'}</span>
                            {item.usedAt && (
                              <span className="text-slate-400">
                                Used by {item.usedByEmail || 'user'} · {formatDateTime(item.usedAt)}
                              </span>
                            )}
                          </div>
                        </div>
                        <div className="flex items-center gap-1.5 shrink-0 self-start sm:self-auto">
                          <button
                            type="button"
                            onClick={() => openEditToken(item)}
                            className="inline-flex items-center gap-1.5 px-2.5 py-1.5 rounded-md border border-[#2b3548] bg-[#181d2a] text-[11px] font-mono font-semibold text-slate-300 hover:text-[#FFD966] hover:border-[#FFD966]/60 transition-colors"
                          >
                            <Pencil className="w-3.5 h-3.5" />
                            EDIT
                          </button>
                          {item.status === 'active' && (
                            <button
                              type="button"
                              onClick={() => handleRevoke(item.id)}
                              disabled={revokingId === item.id}
                              className="inline-flex items-center gap-1.5 px-2.5 py-1.5 rounded-md border border-[#2b3548] bg-[#181d2a] text-[11px] font-mono font-semibold text-slate-300 hover:text-[#F87171] hover:border-red-700/60 transition-colors disabled:opacity-50"
                            >
                              {revokingId === item.id ? (
                                <Loader2 className="w-3.5 h-3.5 animate-spin" />
                              ) : (
                                <Trash2 className="w-3.5 h-3.5" />
                              )}
                              REVOKE
                            </button>
                          )}
                        </div>
                      </div>
                    ))}
                  </div>
                )}
              </div>
            </>
          )}

          {/* ================= USERS ================= */}
          {tab === 'users' && (
            <div className="bg-[#121622] border border-[#232b3d] rounded-xl overflow-hidden">
              <div className="px-4 py-3 border-b border-[#232b3d] flex items-center justify-between gap-2">
                <h3 className="text-xs font-bold font-mono text-slate-100 tracking-wider flex items-center gap-2">
                  <Users className="w-4 h-4 text-[#FFD966]" />
                  REGISTERED ACCOUNTS
                </h3>
                <span className="text-[10px] font-mono text-slate-500">
                  {users.length} {users.length === 1 ? 'user' : 'users'}
                </span>
              </div>
              {users.length === 0 ? (
                <p className="p-5 text-xs font-mono text-slate-500">No users found.</p>
              ) : (
                <div className="overflow-x-auto">
                  <table className="w-full min-w-[1060px] table-fixed text-left text-[11px] font-mono">
                    <colgroup>
                      <col className="w-[18%]" />
                      <col className="w-[20%]" />
                      <col className="w-[9%]" />
                      <col className="w-[7%]" />
                      <col className="w-[13%]" />
                      <col className="w-[12%]" />
                      <col className="w-[12%]" />
                      <col className="w-[9%]" />
                    </colgroup>
                    <thead className="bg-[#0b0e14] text-slate-400 uppercase tracking-wider">
                      <tr className="border-b border-[#232b3d]">
                        <th className="py-2.5 px-2.5 font-semibold whitespace-nowrap">User</th>
                        <th className="py-2.5 px-2.5 font-semibold whitespace-nowrap">Email</th>
                        <th className="py-2.5 px-2.5 font-semibold whitespace-nowrap">Role</th>
                        <th className="py-2.5 px-2.5 font-semibold whitespace-nowrap">Label</th>
                        <th className="py-2.5 px-2.5 font-semibold whitespace-nowrap">Access Expiry</th>
                        <th className="py-2.5 px-2.5 font-semibold whitespace-nowrap">Joined</th>
                        <th className="py-2.5 px-2.5 font-semibold whitespace-nowrap">Last Sign In</th>
                        <th className="py-2.5 px-2.5 font-semibold text-right whitespace-nowrap">Actions</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-[#1e2535]">
                      {users.map((item) => (
                        <tr key={item.id} className="hover:bg-[#181d2a]/60 align-middle">
                          <td className="py-3 px-2.5">
                            <div className="flex items-center gap-2 min-w-0">
                              <span className="w-7 h-7 rounded bg-[#1e2538] flex items-center justify-center text-slate-300 text-[10px] border border-[#2d3852] shrink-0">
                                {(item.name || item.email || 'NA').slice(0, 2).toUpperCase()}
                              </span>
                              <span
                                className="text-slate-100 font-semibold truncate"
                                title={item.name || item.email || 'Unnamed'}
                              >
                                {item.name || 'Unnamed'}
                                {item.email === user?.email && (
                                  <span className="ml-1.5 text-[10px] text-[#FFD966]">(you)</span>
                                )}
                              </span>
                            </div>
                          </td>
                          <td className="py-3 px-2.5 text-slate-300 break-words" title={item.email}>
                            {item.email}
                          </td>
                          <td className="py-3 px-2.5">
                            <span
                              className={`inline-flex items-center gap-1 px-2 py-0.5 rounded text-[10px] font-bold border whitespace-nowrap ${
                                item.role === 'admin'
                                  ? 'bg-amber-950/50 text-[#FFD966] border-amber-700/50'
                                  : 'bg-cyan-950/50 text-[#38BDF8] border-cyan-700/50'
                              }`}
                            >
                              {item.role === 'admin' ? <ShieldCheck className="w-3 h-3 shrink-0" /> : <UserCog className="w-3 h-3 shrink-0" />}
                              {item.role.toUpperCase()}
                            </span>
                          </td>
                          <td className="py-3 px-2.5 text-slate-300">
                            <span className="block truncate" title={item.label || '—'}>
                              {item.label || '—'}
                            </span>
                          </td>
                          <td className="py-3 px-2.5 whitespace-nowrap">
                            <ExpiryBadge expiresAt={item.expiresAt} now={nowTick} />
                          </td>
                          <td className="py-3 px-2.5 text-slate-400 text-[10px] sm:text-[11px] whitespace-nowrap">
                            {formatDateTime(item.createdAt)}
                          </td>
                          <td className="py-3 px-2.5 text-slate-400 text-[10px] sm:text-[11px] whitespace-nowrap">
                            {item.lastLoginAt ? formatDateTime(item.lastLoginAt) : 'Never'}
                          </td>
                          <td className="py-3 px-2.5 text-right">
                            <button
                              type="button"
                              onClick={() => openEditUser(item)}
                              className="inline-flex items-center gap-1.5 px-2 py-1.5 rounded-md border border-[#2b3548] bg-[#181d2a] text-[10px] font-mono font-semibold text-slate-300 hover:text-[#FFD966] hover:border-[#FFD966]/60 whitespace-nowrap transition-colors"
                            >
                              <Pencil className="w-3 h-3 shrink-0" />
                              EDIT
                            </button>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </div>
          )}

          {/* ================= PASSWORD RESETS ================= */}
          {tab === 'resets' && (
            <div className="bg-[#121622] border border-[#232b3d] rounded-xl overflow-hidden">
              <div className="px-4 py-3 border-b border-[#232b3d] flex flex-col sm:flex-row sm:items-center justify-between gap-1">
                <h3 className="text-xs font-bold font-mono text-slate-100 tracking-wider flex items-center gap-2">
                  <Mail className="w-4 h-4 text-[#FFD966]" />
                  PASSWORD RESET REQUESTS
                </h3>
                <span className="text-[10px] font-mono text-slate-500">
                  Issue a one-time reset code for the user · valid 30 min
                </span>
              </div>
              {resets.length === 0 ? (
                <p className="p-5 text-xs font-mono text-slate-500">
                  No password reset requests yet. Requests appear here when users use “Forgot password?”.
                </p>
              ) : (
                <div className="divide-y divide-[#1e2535] max-h-96 overflow-y-auto">
                  {resets.map((item) => {
                    const issued = resetCodes[item.id];
                    return (
                      <div key={item.id} className="px-4 py-3 space-y-2 hover:bg-[#181d2a]/50">
                        <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-2">
                          <div className="min-w-0">
                            <div className="flex flex-wrap items-center gap-2">
                              <span className="text-xs font-mono font-semibold text-slate-100 break-all">
                                {item.email}
                              </span>
                              <span
                                className={`px-2 py-0.5 rounded text-[10px] font-bold font-mono border ${
                                  RESET_STATUS_STYLES[item.status] || RESET_STATUS_STYLES.pending
                                }`}
                              >
                                {item.status === 'code_issued'
                                  ? 'CODE ISSUED'
                                  : item.status === 'completed'
                                    ? 'COMPLETED'
                                    : 'PENDING'}
                              </span>
                            </div>
                            <div className="mt-1 text-[10px] font-mono text-slate-500 flex flex-wrap gap-x-3 gap-y-0.5">
                              {item.name && <span>{item.name}</span>}
                              <span>Requested {formatDateTime(item.requestedAt)}</span>
                              {item.completedAt && <span>Completed {formatDateTime(item.completedAt)}</span>}
                            </div>
                          </div>
                          {item.status !== 'completed' && (
                            <button
                              type="button"
                              onClick={() => handleIssueResetCode(item.id)}
                              disabled={issuingId === item.id}
                              className="inline-flex items-center justify-center gap-1.5 px-3 py-2 rounded-md bg-[#FFD966] hover:bg-[#ffe38a] text-black font-mono font-bold text-[11px] tracking-wider transition-all shadow-md active:scale-[0.99] disabled:opacity-60 shrink-0 self-start sm:self-auto"
                            >
                              {issuingId === item.id ? (
                                <Loader2 className="w-3.5 h-3.5 animate-spin" />
                              ) : (
                                <KeyRound className="w-3.5 h-3.5" />
                              )}
                              {item.status === 'code_issued' ? 'NEW RESET CODE' : 'GENERATE RESET CODE'}
                            </button>
                          )}
                        </div>

                        {issued && (
                          <div className="p-2.5 rounded-md bg-[#0b0e14] border border-[#2b3548] flex flex-col sm:flex-row sm:items-center gap-2">
                            <code className="flex-1 text-sm font-mono font-bold text-[#FFD966] tracking-widest select-all">
                              {issued.code}
                            </code>
                            <span className="text-[10px] font-mono text-slate-500">
                              Expires {formatDateTime(issued.expiresAt)}
                            </span>
                            <CopyButton text={issued.code} label="Copy code" />
                          </div>
                        )}
                      </div>
                    );
                  })}
                </div>
              )}
            </div>
          )}
        </div>
      </div>

      {/* ================= EDIT TOKEN / USER MODAL ================= */}
      {editTarget && (
        <div
          className="fixed inset-0 z-[60] flex items-start sm:items-center justify-center bg-black/75 backdrop-blur-sm p-3 sm:p-6 overflow-y-auto"
          onClick={(e) => {
            e.stopPropagation();
            if (!savingEdit) setEditTarget(null);
          }}
        >
          <form
            onSubmit={handleSaveEdit}
            onClick={(e) => e.stopPropagation()}
            className="w-full max-w-md bg-[#0e121b] border border-[#2b3548] rounded-xl shadow-2xl overflow-hidden my-4"
          >
            <div className="p-4 border-b border-[#232b3d] bg-gradient-to-r from-[#121622] via-[#141a26] to-[#121622] flex items-start justify-between gap-3">
              <div className="min-w-0">
                <div className="flex items-center gap-2 text-[10px] font-mono uppercase tracking-widest text-[#FFD966]">
                  {editTarget.kind === 'token' ? (
                    <KeyRound className="w-3.5 h-3.5" />
                  ) : (
                    <UserCog className="w-3.5 h-3.5" />
                  )}
                  {editTarget.kind === 'token' ? 'Access Token' : 'Account'}
                </div>
                <h3 className="mt-1 text-base font-black font-mono text-slate-100 tracking-wide">
                  {editTarget.title}
                </h3>
                <p className="text-[11px] font-mono text-slate-400 mt-0.5 break-all">{editTarget.subtitle}</p>
              </div>
              <button
                type="button"
                onClick={() => setEditTarget(null)}
                disabled={savingEdit}
                className="p-2 rounded-md bg-[#181d2a] border border-[#2b3548] text-slate-400 hover:text-slate-100 transition-colors disabled:opacity-50 shrink-0"
                aria-label="Close edit dialog"
              >
                <X className="w-4 h-4" />
              </button>
            </div>

            <div className="p-4 sm:p-5 space-y-4">
              {editError && (
                <div className="p-3 bg-red-950/40 border border-red-700/50 rounded-md flex items-start gap-2 text-xs text-red-300 font-mono">
                  <AlertTriangle className="w-4 h-4 text-[#F87171] shrink-0 mt-0.5" />
                  <span>{editError}</span>
                </div>
              )}

              <div>
                <label className="block text-[10px] uppercase font-mono tracking-widest text-slate-400 mb-1.5">
                  Account Role
                </label>
                <select
                  value={editForm.role}
                  onChange={(e) => setEditForm((prev) => ({ ...prev, role: e.target.value }))}
                  className={INPUT_CLASS}
                >
                  <option value="admin">Admin (full access)</option>
                  <option value="user">Trainer (view only)</option>
                </select>
              </div>

              <div>
                <label className="block text-[10px] uppercase font-mono tracking-widest text-slate-400 mb-1.5">
                  Label (optional)
                </label>
                <input
                  type="text"
                  value={editForm.label}
                  onChange={(e) => setEditForm((prev) => ({ ...prev, label: e.target.value }))}
                  placeholder="e.g. Site Officer"
                  className={INPUT_CLASS}
                />
              </div>

              <ExpiryField
                neverExpires={editForm.neverExpires}
                setNeverExpires={(value) => setEditForm((prev) => ({ ...prev, neverExpires: value }))}
                hours={editForm.expiresInHours}
                setHours={(value) => setEditForm((prev) => ({ ...prev, expiresInHours: value }))}
                inputClassName={INPUT_CLASS}
              />
              <p className="text-[10px] font-mono text-slate-500 leading-relaxed">
                {editForm.neverExpires
                  ? 'Unrestricted access — no expiry is enforced.'
                  : `Timed access — expires in ${editForm.expiresInHours || 0} hour(s) from now.`}{' '}
                {editTarget.kind === 'token'
                  ? 'Edits apply immediately to this token.'
                  : 'Edits apply immediately; expired accounts cannot sign in.'}
              </p>
            </div>

            <div className="p-4 border-t border-[#232b3d] bg-[#0b0e14] flex items-center justify-end gap-2">
              <button
                type="button"
                onClick={() => setEditTarget(null)}
                disabled={savingEdit}
                className="px-4 py-2.5 rounded-md border border-[#2b3548] bg-[#181d2a] text-xs font-mono font-semibold text-slate-300 hover:text-slate-100 transition-colors disabled:opacity-50"
              >
                CANCEL
              </button>
              <button
                type="submit"
                disabled={savingEdit}
                className="inline-flex items-center justify-center gap-2 px-4 py-2.5 rounded-md bg-[#FFD966] hover:bg-[#ffe38a] text-black font-mono font-bold text-xs tracking-wider transition-all shadow-md active:scale-[0.99] disabled:opacity-60"
              >
                {savingEdit ? <Loader2 className="w-4 h-4 animate-spin" /> : <Check className="w-4 h-4" />}
                {savingEdit ? 'SAVING...' : 'SAVE CHANGES'}
              </button>
            </div>
          </form>
        </div>
      )}
    </div>
  );
}
