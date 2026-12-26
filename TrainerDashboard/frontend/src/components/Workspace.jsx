import { useState, useEffect } from 'react';
import {
  LayoutDashboard,
  Activity,
  Users,
  Boxes,
  ChartColumn,
  ClipboardList,
  FileDown,
  Settings,
  PanelLeft,
  KeyRound,
  Maximize,
  Minimize,
  Sun,
  Moon,
} from 'lucide-react';
import { dayString, metrics, result, scenarios, outcomeLabels, formatDuration } from '../sessions';

const pages = [
  ['Overview', LayoutDashboard],
  ['Live sessions', Activity],
  ['Trainees', Users],
  ['Scenarios', Boxes],
  ['Analytics', ChartColumn],
  ['Assessment log', ClipboardList],
  ['Reports', FileDown],
  ['Settings', Settings],
];

export function Navigation({ view, navigate, admin, collapsed, toggle, light, theme }) {
  const [full, setFull] = useState(false);
  const [notice, setNotice] = useState('');
  useEffect(() => {
    const sync = () => setFull(Boolean(document.fullscreenElement));
    document.addEventListener('fullscreenchange', sync);
    return () => document.removeEventListener('fullscreenchange', sync);
  }, []);
  async function present() {
    try {
      if (document.fullscreenElement) await document.exitFullscreen();
      else await document.documentElement.requestFullscreen();
    } catch {
      setNotice('Fullscreen unavailable');
    }
  }
  return (
    <nav className="rail" aria-label="Dashboard">
      <button
        className="sidebar-toggle"
        aria-label="Toggle sidebar"
        aria-expanded={!collapsed}
        onClick={toggle}
        title="Toggle sidebar"
      >
        <PanelLeft />
        <span>Navigation</span>
      </button>
      {pages.map(([name, Icon]) => (
        <button
          key={name}
          aria-current={view === name ? 'page' : undefined}
          title={name}
          onClick={() => navigate(name)}
        >
          <Icon />
          <span>{name}</span>
        </button>
      ))}
      {admin && (
        <button onClick={admin} title="Access management">
          <KeyRound />
          <span>Access management</span>
        </button>
      )}
      <button title="Switch theme" onClick={theme}>
        {light ? <Moon /> : <Sun />}
        <span>{light ? 'Dark theme' : 'Light theme'}</span>
      </button>
      {document.fullscreenEnabled && (
        <button title="Presentation mode" onClick={present}>
          {full ? <Minimize /> : <Maximize />}
          <span>{full ? 'Exit fullscreen' : 'Present'}</span>
        </button>
      )}
      {notice && !collapsed && <small>{notice}</small>}
    </nav>
  );
}

export function Insights({ attempts, groups, drill }) {
  if (!attempts.length) return null;
  const early = attempts.filter((a) => result(a) === 'abandoned').length;
  const ranked = Object.entries(groups)
    .map(([key, items]) => ({ key, ...metrics(items) }))
    .filter((a) => a.scored && a.passed < a.scored)
    .sort((a, b) => a.rate - b.rate);
  const low = ranked[0];
  if (!low && !early) return null;
  return (
    <div className="insights">
      {early > 0 && (
        <button onClick={() => drill({ outcome: 'abandoned' })}>
          <b>
            {early} of {attempts.length} attempts ended early
          </b>
          <small>Review interrupted attempts →</small>
        </button>
      )}
      {low && (
        <button onClick={() => drill({ scenario: low.key, outcome: 'failed' })}>
          <b>
            {scenarios[low.key] || low.key} · {low.rate}% passed
          </b>
          <small>
            Review {low.scored - low.passed} failed of {low.scored} scored attempts →
          </small>
        </button>
      )}
    </div>
  );
}

export function Reports({ rows, scope, filtered }) {
  const records = rows.flatMap((row) =>
    row.attempts
      .filter((a) => !filtered.outcome || filtered.outcome === result(a))
      .map((a) => [
        row.traineeId,
        dayString(row.date),
        scenarios[a.scenario] || a.scenarioTitle || a.scenario,
        a.mode,
        outcomeLabels[result(a)],
        ['passed', 'failed'].includes(result(a)) ? a.score + '/' + a.totalAnswered : '—',
        formatDuration(a.durationSeconds),
        row.sessionId,
      ]),
  );
  const headings = [
    'Trainee',
    'Session date',
    'Scenario',
    'Mode',
    'Outcome',
    'Score',
    'Duration',
    'Session ID',
  ];
  function download() {
    const csv = [headings, ...records]
      .map((row) =>
        row
          .map((value) => {
            const text = String(value ?? '');
            const safe = /^[\s]*[=+@-]/.test(text) ? "'" + text : text;
            return '"' + safe.replaceAll('"', '""') + '"';
          })
          .join(','),
      )
      .join('\r\n');
    const a = document.createElement('a');
    a.href = URL.createObjectURL(new Blob(['\ufeff', csv], { type: 'text/csv;charset=utf-8' }));
    a.download = 'training-attempts.csv';
    a.click();
    setTimeout(() => URL.revokeObjectURL(a.href), 1000);
  }
  return (
    <section className="report">
      <h2>Training attempts · {records.length}</h2>
      <p>{scope}</p>
      <div className="actions">
        <button disabled={!records.length} onClick={download}>
          Download CSV
        </button>
        <button disabled={!records.length} onClick={() => window.print()}>
          Print / Save PDF
        </button>
      </div>
      {records.length > 0 && (
        <div className="report-line report-head">
          {headings.slice(0, 7).map((name) => (
            <b key={name}>{name}</b>
          ))}
        </div>
      )}
      {records.map((record, i) => (
        <div className="report-line" key={i}>
          {record.slice(0, 7).map((v, j) => (
            <span key={j}>{v}</span>
          ))}
        </div>
      ))}
      {!records.length && <p>No matching attempts</p>}
    </section>
  );
}

export function AnimatedValue({ value }) {
  const [display, setDisplay] = useState(value);
  useEffect(() => {
    if (!Number.isFinite(parseFloat(value)) || window.matchMedia('(prefers-reduced-motion: reduce)').matches)
      return;
    const start = performance.now();
    let frame;
    function tick(now) {
      const fraction = Math.min(1, (now - start) / 400);
      setDisplay(
        Math.round(parseFloat(value) * (1 - (1 - fraction) ** 3)) + (String(value).endsWith('%') ? '%' : ''),
      );
      if (fraction < 1) frame = requestAnimationFrame(tick);
    }
    frame = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(frame);
  }, [value]);
  return <strong>{Number.isFinite(parseFloat(value)) ? display : value}</strong>;
}
