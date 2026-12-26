import { Navigation, Reports, Insights, AnimatedValue } from './components/Workspace';
import Monitor from './components/Monitor';

import { lazy, Suspense } from 'react';
import { dayString, outcomeLabels } from './sessions';
import { useState, useEffect, useCallback, useRef } from 'react';
import axios from 'axios';
import {
  HardHat,
  RefreshCw,
  Search,
  ChevronDown,
  ChevronLeft,
  ChevronRight,
  FileDown,
  KeyRound,
  LogOut,
  CalendarDays,
  Layers,
  CircleCheck,
  Target,
  ChartNoAxesColumn,
  SlidersHorizontal,
  ArrowUpRight,
  Glasses,
  Smartphone,
  ListFilter,
} from 'lucide-react';
import { formatDuration, metrics, result, scenarios, statuses, summarize } from './sessions';
import SessionDetailModal from './components/SessionDetailModal';
import AuthScreen from './components/AuthScreen';
import AdminAccessModal from './components/AdminAccessModal';
import {
  API_BASE_URL,
  getStoredToken,
  getStoredUser,
  setStoredAuth,
  clearStoredAuth,
  applyAuthHeader,
  authHeaders,
} from './auth';

const Explore = lazy(() => import('./components/Explore'));
const Analytics = lazy(() => import('./components/Analytics'));
const blankFilters = { trainee: '', search: '', outcome: '', status: '' };
const pageSize = 8;
const percent = (value) => (value == null ? '—' : value + '%');
const dateFormat = new Intl.DateTimeFormat(undefined, { day: 'numeric', month: 'short', year: 'numeric' });
const timeFormat = new Intl.DateTimeFormat(undefined, { hour: '2-digit', minute: '2-digit' });

function matches(row, filters) {
  const { search, outcome, status } = filters;
  if (filters.trainee && filters.trainee !== (row.traineeId || 'Unknown')) return false;
  if (status && row.status !== status) return false;
  const fields = [row.traineeId, row.sessionId, row.deviceModel, ...row.attempts.map((a) => a.sessionId)];
  if (!fields.join(' ').toLowerCase().includes(search.trim().toLowerCase())) return false;
  return !outcome || row.attempts.some((a) => result(a) === outcome);
}

function SessionRow({ row, open, token, select }) {
  const [expanded, setExpanded] = useState(false);
  const id = row.sessionId || row._id;
  const names = [
    ...new Set(
      row.attempts.map((a) => scenarios[a.scenario] || a.scenarioTitle || a.scenario || 'Unclassified'),
    ),
  ];
  const modes = [...new Set(row.attempts.map((a) => a.mode).filter(Boolean))];
  return (
    <>
      <tr onClick={open}>
        <td>
          <button
            onClick={(e) => {
              e.stopPropagation();
              setExpanded(!expanded);
            }}
            aria-label="Expand attempts"
            aria-expanded={expanded}
            className="expand"
          >
            <ChevronDown size={15} />
          </button>
          <button
            className="trainee"
            onClick={(e) => {
              e.stopPropagation();
              select(row.traineeId || 'Unknown');
            }}
            aria-label={'View profile for ' + row.traineeId}
          >
            {row.traineeId || 'Unknown'}
            <ArrowUpRight size={14} />
          </button>
        </td>
        <td title={names.join(', ')}>
          {names.length > 1 ? names.length + ' scenarios' : names[0] || 'No attempts'}
          {row.attempts.length > 1 && <small>{row.attempts.length} attempts</small>}
        </td>
        <td className="modes">
          {modes.map((mode) => (
            <span key={mode}>
              {mode === 'VR' ? <Glasses /> : <Smartphone />}
              {mode}
            </span>
          ))}
        </td>
        <td>
          <div className="badges">
            {Object.entries(outcomeLabels).map(
              ([key, label]) =>
                row.counts[key] && (
                  <span key={key} className={'badge ' + key}>
                    {row.attempts.length > 1 ? row.counts[key] + ' ' + label.toLowerCase() : label}
                  </span>
                ),
            )}
            {!row.attempts.length && '—'}
          </div>
        </td>
        <td>{row.possible ? percent(Math.round((100 * row.points) / row.possible)) : '—'}</td>
        <td>{statuses[row.status] || row.status}</td>
        <td>{formatDuration(row.durationSeconds)}</td>
        <td>
          {row.date && (
            <>
              {dateFormat.format(row.date)}
              <small>{timeFormat.format(row.date)}</small>
            </>
          )}
        </td>
        <td>
          <a
            className="pdf"
            onClick={(e) => e.stopPropagation()}
            href={
              API_BASE_URL +
              '/api/sessions/' +
              encodeURIComponent(id) +
              '/report.pdf?token=' +
              encodeURIComponent(token)
            }
            target="_blank"
            rel="noreferrer"
            aria-label="Download PDF"
            title="Download PDF"
          >
            <FileDown size={17} />
          </a>
        </td>
      </tr>
      {expanded && (
        <tr className="inline-detail">
          <td colSpan={9}>
            <button onClick={open}>View full session →</button>
            {row.attempts.map((a, i) => (
              <div key={a.sessionId || i}>
                {i + 1}. {scenarios[a.scenario] || a.scenarioTitle || a.scenario} · {a.mode} ·{' '}
                {outcomeLabels[result(a)]} · {formatDuration(a.durationSeconds)}
              </div>
            ))}
          </td>
        </tr>
      )}
    </>
  );
}

function Dashboard({ user, token, onLogout }) {
  const [sessions, setSessions] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [autoRefresh, setAutoRefresh] = useState(false);
  const [lastUpdated, setLastUpdated] = useState(null);
  const [selectedSession, setSelectedSession] = useState(null);
  const [adminOpen, setAdminOpen] = useState(false);
  const [period, setPeriod] = useState('');
  const [filters, setFilters] = useState(blankFilters);
  const [expanded, setExpanded] = useState(false);
  const [page, setPage] = useState(1);
  const [limited, setLimited] = useState(false);
  const [view, setView] = useState('Overview');
  const [profile, setProfile] = useState('');
  const [light, setLight] = useState(() => localStorage.getItem('dashboard-theme') === 'light');
  const [collapsed, setCollapsed] = useState(() => window.innerWidth < 1450);
  const [mode, setMode] = useState('');
  const [scenario, setScenario] = useState('');
  const [range, setRange] = useState(null);
  const syncing = autoRefresh || view === 'Live sessions';
  function theme() {
    localStorage.setItem('dashboard-theme', light ? 'dark' : 'light');
    setLight(!light);
  }
  function navigate(name) {
    setView(name);
    setProfile('');
    setPage(1);
    window.scrollTo(0, 0);
  }
  function select(name) {
    navigate('Trainees');
    setProfile(name);
  }
  function zoom(from, to) {
    setRange([from, to]);
    setPeriod('');
    setPage(1);
  }
  useEffect(() => {
    function keydown(e) {
      if (
        e.ctrlKey ||
        e.metaKey ||
        e.altKey ||
        /INPUT|TEXTAREA|SELECT/.test(e.target.tagName) ||
        document.querySelector('dialog[open]') ||
        adminOpen
      )
        return;
      if (e.key === '/') {
        e.preventDefault();
        setView('Assessment log');
        requestAnimationFrame(() => document.querySelector('#log input[type=search]')?.focus());
      }
      if (e.key === 'Escape' && profile) setProfile('');
    }
    document.addEventListener('keydown', keydown);
    return () => document.removeEventListener('keydown', keydown);
  }, [adminOpen, profile]);
  const pending = useRef(false);

  const fetchSessions = useCallback(async () => {
    if (pending.current) return;
    pending.current = true;
    const config = { headers: authHeaders(token), timeout: 15000 };
    try {
      let response;
      try {
        response = await axios.get(API_BASE_URL + '/api/sessions', { ...config, params: { limit: 250 } });
      } catch (err) {
        if (err.response?.status !== 404) throw err;
        response = await axios.get(API_BASE_URL + '/api/dashboard/results', config);
      }
      const { data, total } = response.data;
      if (!Array.isArray(data)) throw new Error('Invalid session list');
      setLimited(total > data.length);
      setSessions(
        data.map((item) => {
          const date = new Date(item.timestamp || item.startedAt || item.completedAt);
          return {
            ...item,
            ...summarize(item),
            status: item.status || 'completed',
            date: isNaN(date.getTime()) ? null : date,
          };
        }),
      );
      setLastUpdated(new Date());
      setError('');
    } catch (err) {
      if (err.response?.status === 401) onLogout();
      else setError('Could not update sessions. Check your connection and refresh.');
    } finally {
      pending.current = false;
      setLoading(false);
    }
  }, [token, onLogout]);

  useEffect(() => {
    fetchSessions();
  }, [fetchSessions]);
  useEffect(() => {
    if (!syncing) return;
    const timer = setInterval(fetchSessions, 5000);
    return () => clearInterval(timer);
  }, [syncing, fetchSessions]);

  const start = new Date(lastUpdated);
  start.setHours(0, 0, 0, 0);
  start.setDate(start.getDate() - Number(period) + 1);
  const scoped =
    !mode && !scenario
      ? sessions
      : sessions.flatMap((row) => {
          const attempts = row.attempts.filter(
            (a) => (!mode || mode === a.mode) && (!scenario || scenario === (a.scenario || 'UNKNOWN')),
          );
          return attempts.length ? [{ ...row, ...summarize({ trainingSession: true, attempts }) }] : [];
        });
  const rows = scoped.filter((row) =>
    range
      ? dayString(row.date) >= range[0] && dayString(row.date) <= range[1]
      : !period || (row.date >= start && row.date <= lastUpdated),
  );
  const allScenarios = [...new Set(sessions.flatMap((r) => r.attempts.map((a) => a.scenario || 'UNKNOWN')))];
  const scope = [
    range ? range.join(' – ') : period ? 'Last ' + period + ' days' : 'All dates',
    mode,
    scenarios[scenario] || scenario,
  ].filter(Boolean);
  const attempts = rows.flatMap((row) => row.attempts);
  const stats = metrics(attempts);
  const groups = Object.create(null);
  for (const attempt of attempts) {
    const key = attempt.scenario || 'UNKNOWN';
    groups[key] ??= [];
    groups[key].push(attempt);
  }
  const filtered = rows.filter((row) => matches(row, filters));
  const pages = Math.max(1, Math.ceil(filtered.length / pageSize));
  const current = Math.min(page, pages);
  const offset = (current - 1) * pageSize;
  const active = Object.values(filters).some(Boolean) || Boolean(mode || scenario || period || range);
  const change = (update) => {
    setFilters({ ...filters, ...update });
    setPage(1);
  };
  const drill = (update) => {
    const { scenario: target, ...rest } = update;
    if (target) setScenario(target);
    change({ ...blankFilters, ...rest });
    setExpanded(true);
    setView('Assessment log');
    window.scrollTo(0, 0);
  };
  const cards = [
    [
      'Sessions',
      rows.length,
      Layers,
      rows.filter((row) => row.status === 'in_progress').length + ' in progress',
      'gold',
    ],
    ['Completed attempts', stats.completed, CircleCheck, 'Of ' + attempts.length + ' attempts', 'blue'],
    [
      'Pass rate',
      percent(stats.rate),
      Target,
      stats.passed + ' of ' + stats.scored + ' scored attempts passed',
      'green',
    ],
    [
      'Average score',
      percent(stats.average),
      ChartNoAxesColumn,
      'Across ' + stats.scored + ' scored attempts',
      'purple',
    ],
  ];

  return (
    <>
      <div className={'dashboard ' + (light ? 'light ' : '') + (collapsed ? 'compact' : '')}>
        <div className="hazard-stripes h-2" />
        <header>
          <div className="wrap top">
            <div className="brand">
              <i>
                <HardHat size={32} />
              </i>
              <div>
                <h1>
                  CoalMineVR <em>/</em> <span>Trainer Dashboard</span>
                </h1>
                <small>Hazard avoidance &amp; mine rescue skill assessment system</small>
              </div>
            </div>
            <div className="sync">
              <span>{lastUpdated && 'Updated ' + timeFormat.format(lastUpdated)}</span>
              <button
                onClick={() => {
                  setLoading(true);
                  fetchSessions();
                }}
                disabled={loading}
                aria-label="Refresh"
                title="Refresh"
              >
                <RefreshCw size={16} className={loading ? 'animate-spin' : ''} />
              </button>
              <label>
                <input
                  type="checkbox"
                  checked={syncing}
                  disabled={view === 'Live sessions'}
                  onChange={(e) => setAutoRefresh(e.target.checked)}
                />
                Live sync
              </label>
            </div>
            <details
              className="account"
              onBlur={(e) => {
                if (!e.currentTarget.contains(e.relatedTarget)) e.currentTarget.open = false;
              }}
              onKeyDown={(e) => {
                if (e.key === 'Escape') e.currentTarget.open = false;
              }}
            >
              <summary>
                <b>{(user.name || user.email || 'U')[0].toUpperCase()}</b>
                <span>{user.name || user.role}</span>
                <ChevronDown size={15} />
              </summary>
              <div>
                {user.role === 'admin' && (
                  <button
                    onClick={(event) => {
                      event.currentTarget.closest('details').open = false;
                      setAdminOpen(true);
                    }}
                  >
                    <KeyRound size={16} />
                    Access tokens
                  </button>
                )}
                <button onClick={onLogout}>
                  <LogOut size={16} />
                  Sign out
                </button>
              </div>
            </details>
          </div>
        </header>
        <div className="layout">
          <Navigation
            view={view}
            navigate={navigate}
            admin={user.role === 'admin' ? () => setAdminOpen(true) : null}
            collapsed={collapsed}
            toggle={() => setCollapsed(!collapsed)}
            light={light}
            theme={theme}
          />
          <main className="wrap">
            <div className="line">
              <h2 className="page-title">{view}</h2>
              {view !== 'Settings' && (
                <>
                  <select
                    aria-label="Dashboard mode"
                    value={mode}
                    onChange={(e) => {
                      setMode(e.target.value);
                      setPage(1);
                    }}
                  >
                    <option value="">All modes</option>
                    <option>AR</option>
                    <option>VR</option>
                  </select>
                  <select
                    aria-label="Dashboard scenario"
                    value={scenario}
                    onChange={(e) => {
                      setScenario(e.target.value);
                      setPage(1);
                    }}
                  >
                    <option value="">All scenarios</option>
                    {allScenarios.map((k) => (
                      <option key={k} value={k}>
                        {scenarios[k] || k}
                      </option>
                    ))}
                  </select>
                  <label className="period">
                    <CalendarDays size={16} />
                    <select
                      aria-label="Reporting period"
                      value={range ? 'range' : period}
                      onChange={(e) => {
                        setRange(null);
                        setPeriod(e.target.value);
                        setPage(1);
                      }}
                    >
                      {range && <option value="range">{range.join(' – ')}</option>}
                      <option value="">All dates</option>
                      <option value="1">Today</option>
                      <option value="7">Last 7 days</option>
                      <option value="30">Last 30 days</option>
                      <option value="90">Last 90 days</option>
                    </select>
                  </label>
                </>
              )}
            </div>
            {view !== 'Settings' && (
              <div className="chips">
                {mode && <button onClick={() => setMode('')}>{mode} ×</button>}
                {scenario && (
                  <button onClick={() => setScenario('')}>{scenarios[scenario] || scenario} ×</button>
                )}
                {(range || period) && (
                  <button
                    onClick={() => {
                      setRange(null);
                      setPeriod('');
                    }}
                  >
                    {scope[0]} ×
                  </button>
                )}
                {(view === 'Assessment log' || view === 'Reports') &&
                  Object.entries(filters).map(
                    ([k, v]) =>
                      v && (
                        <button key={k} onClick={() => change({ [k]: '' })}>
                          {k} · {scenarios[v] || outcomeLabels[v] || v} ×
                        </button>
                      ),
                  )}
              </div>
            )}
            {limited && (
              <p>
                Showing the latest {sessions.length} sessions. Date filters and analytics apply to these
                sessions.
              </p>
            )}
            {error && <p role="alert">{error}</p>}
            {!lastUpdated && loading ? (
              <div className="skeleton" />
            ) : view === 'Settings' ? (
              <section className="settings">
                <h2>Display and controls</h2>
                <button className="data-row" onClick={theme}>
                  Theme <b>{light ? 'Light' : 'Dark'}</b>
                </button>
                <button className="data-row" onClick={() => setAutoRefresh(!autoRefresh)}>
                  Automatic refresh every 5 seconds <b>{autoRefresh ? 'On' : 'Off'}</b>
                </button>
                <p>Press / to search sessions. Press Escape to close a profile or session.</p>
              </section>
            ) : view === 'Live sessions' ? (
              <Monitor
                rows={rows}
                open={setSelectedSession}
                updated={lastUpdated}
                error={error}
                token={token}
              />
            ) : view === 'Overview' ? (
              <>
                <div className="cards">
                  {cards.map(([label, value, Icon, hint, color]) => (
                    <section key={label}>
                      <i className={color}>
                        <Icon size={20} />
                      </i>
                      {label}
                      <AnimatedValue value={lastUpdated ? value : '—'} />
                      <small>{lastUpdated ? hint : loading ? 'Loading…' : 'Unavailable'}</small>
                    </section>
                  ))}
                </div>
                <Suspense fallback={<section className="empty">Loading charts…</section>}>
                  <Analytics
                    rows={rows}
                    attempts={attempts}
                    groups={groups}
                    period={period}
                    updated={lastUpdated}
                    drill={drill}
                    zoom={zoom}
                    setMode={(value) => {
                      setMode(value);
                      setPage(1);
                    }}
                    mode={mode}
                  />
                </Suspense>
                <Insights attempts={attempts} groups={groups} drill={drill} />
              </>
            ) : ['Analytics', 'Trainees', 'Scenarios'].includes(view) ? (
              <Suspense fallback={<div className="skeleton" />}>
                <Explore
                  key={view}
                  view={view}
                  rows={rows}
                  attempts={attempts}
                  groups={groups}
                  profile={profile}
                  select={select}
                  open={setSelectedSession}
                  token={token}
                  drill={drill}
                  zoom={zoom}
                  sessions={scoped}
                />
              </Suspense>
            ) : (
              <section id="log">
                <div className="line">
                  <h2>
                    Matching sessions <span>{filtered.length}</span>
                  </h2>
                  {active && (
                    <button
                      className="clear"
                      onClick={() => {
                        change(blankFilters);
                        setPeriod('');
                        setMode('');
                        setScenario('');
                        setRange(null);
                      }}
                    >
                      Clear filters
                    </button>
                  )}
                </div>
                <div className="tools">
                  <label>
                    <Search size={17} />
                    <input
                      type="search"
                      aria-label="Search trainee, session or device"
                      title="Search by trainee, session ID or device"
                      placeholder="Search sessions"
                      value={filters.search}
                      onChange={(e) => change({ search: e.target.value })}
                    />
                  </label>
                  <button className="toggle" onClick={() => setExpanded(!expanded)} aria-expanded={expanded}>
                    <SlidersHorizontal size={16} />
                    Filters
                  </button>
                  <div className={expanded ? 'filters expanded' : 'filters'}>
                    <select
                      aria-label="Attempt outcome"
                      value={filters.outcome}
                      onChange={(e) => change({ outcome: e.target.value })}
                    >
                      <option value="">All outcomes</option>
                      <option value="failed">Has failed attempts</option>
                      <option value="passed">Has passed attempts</option>
                      <option value="abandoned">Ended early</option>
                      <option value="in_progress">In progress</option>
                      <option value="unscored">Unscored</option>
                    </select>
                    <select
                      aria-label="Session status"
                      value={filters.status}
                      onChange={(e) => change({ status: e.target.value })}
                    >
                      <option value="">All statuses</option>
                      {Object.entries(statuses).map(([key, label]) => (
                        <option key={key} value={key}>
                          {label}
                        </option>
                      ))}
                    </select>
                  </div>
                </div>
                {view === 'Reports' ? (
                  <Reports
                    rows={filtered}
                    filtered={filters}
                    scope={[...scope, ...Object.values(filters).filter(Boolean)].join(' · ')}
                  />
                ) : (
                  <>
                    <table>
                      <thead>
                        <tr>
                          {[
                            'Trainee',
                            'Scenario',
                            'Mode',
                            'Attempt outcomes',
                            'Score',
                            'Session status',
                            'Duration',
                            'Date',
                            'Report',
                          ].map((label) => (
                            <th key={label}>{label}</th>
                          ))}
                        </tr>
                      </thead>
                      <tbody>
                        {filtered.slice(offset, offset + pageSize).map((row) => (
                          <SessionRow
                            key={row.sessionId || row._id}
                            row={row}
                            select={select}
                            open={() => setSelectedSession(row)}
                            token={token}
                          />
                        ))}
                      </tbody>
                    </table>
                    {!filtered.length && (
                      <div className="empty">
                        <ListFilter />
                        {!lastUpdated
                          ? loading
                            ? 'Loading sessions…'
                            : 'Sessions unavailable'
                          : active
                            ? 'No sessions match your filters'
                            : 'No sessions in this period'}
                      </div>
                    )}
                    {!!filtered.length && (
                      <div className="line pager">
                        <span>
                          {offset + 1}–{Math.min(offset + pageSize, filtered.length)} of {filtered.length}{' '}
                          sessions
                        </span>
                        <button
                          aria-label="Previous page"
                          disabled={current === 1}
                          onClick={() => setPage(current - 1)}
                        >
                          <ChevronLeft size={16} />
                        </button>
                        {current} / {pages}
                        <button
                          aria-label="Next page"
                          disabled={current === pages}
                          onClick={() => setPage(current + 1)}
                        >
                          <ChevronRight size={16} />
                        </button>
                      </div>
                    )}
                  </>
                )}
              </section>
            )}
          </main>
        </div>
      </div>
      {selectedSession && (
        <SessionDetailModal
          session={selectedSession}
          apiBaseUrl={API_BASE_URL}
          authToken={token}
          onClose={() => setSelectedSession(null)}
        />
      )}
      {adminOpen && user.role === 'admin' && (
        <AdminAccessModal
          apiBaseUrl={API_BASE_URL}
          token={token}
          user={user}
          onClose={() => setAdminOpen(false)}
        />
      )}
    </>
  );
}

export default function App() {
  const [authToken, setAuthToken] = useState(() => getStoredToken());
  const [user, setUser] = useState(() => getStoredUser());
  const [checkingAuth, setCheckingAuth] = useState(() => Boolean(getStoredToken()));

  useEffect(() => {
    applyAuthHeader(authToken);
  }, [authToken]);

  const handleAuthenticated = useCallback((token, nextUser) => {
    setStoredAuth(token, nextUser);
    applyAuthHeader(token);
    setAuthToken(token);
    setUser(nextUser);
  }, []);

  const handleLogout = useCallback(() => {
    clearStoredAuth();
    applyAuthHeader(null);
    setAuthToken('');
    setUser(null);
  }, []);

  // Validate any persisted session against the backend before showing the dashboard.
  useEffect(() => {
    let cancelled = false;
    const storedToken = getStoredToken();
    if (!storedToken) return undefined;

    (async () => {
      try {
        const res = await axios.get(`${API_BASE_URL}/api/auth/me`, {
          headers: authHeaders(storedToken),
          timeout: 8000,
        });
        if (cancelled) return;
        if (res.data?.user) {
          setUser(res.data.user);
          setStoredAuth(storedToken, res.data.user);
        }
      } catch (err) {
        if (cancelled) return;
        if (err.response?.status === 401) {
          clearStoredAuth();
          applyAuthHeader(null);
          setAuthToken('');
          setUser(null);
        }
        // On network errors keep the persisted session so offline fallback still opens.
      } finally {
        if (!cancelled) setCheckingAuth(false);
      }
    })();

    return () => {
      cancelled = true;
    };
  }, []);

  if (checkingAuth) {
    return (
      <div className="min-h-screen bg-[#090b10] text-slate-100 flex flex-col font-sans selection:bg-[#FFD966] selection:text-black">
        <div className="flex-1 flex flex-col items-center justify-center gap-4">
          <div className="p-3 bg-[#1a2030] border border-[#FFD966]/40 rounded-xl text-[#FFD966]">
            <HardHat className="w-9 h-9 stroke-[2.2]" />
          </div>
          <div className="flex items-center gap-2 text-xs font-mono text-slate-400 tracking-widest">
            <RefreshCw className="w-4 h-4 animate-spin text-[#FFD966]" />
            Verifying session…
          </div>
        </div>
      </div>
    );
  }

  if (!authToken || !user) {
    return <AuthScreen apiBaseUrl={API_BASE_URL} onAuthenticated={handleAuthenticated} />;
  }

  return <Dashboard user={user} token={authToken} onLogout={handleLogout} />;
}
