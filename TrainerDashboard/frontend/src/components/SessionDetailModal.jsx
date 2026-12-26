import { formatDuration, summarize, statuses, result } from '../sessions';
import React, { useEffect, useMemo, useState } from 'react';
import axios from 'axios';
import {
  X,
  FileDown,
  Clock,
  User,
  Glasses,
  Smartphone,
  Cpu,
  CalendarDays,
  CheckCircle2,
  AlertTriangle,
  Activity,
  ShieldCheck,
  ListChecks,
  Loader2,
} from 'lucide-react';

const SCENARIO_META = {
  S01_ROOF_GAS_SMOKE: {
    label: 'Scenario 01 - Roof Fall, Toxic Gas & Smoke Maze',
    short: 'S01',
  },
  S02_BLASTING: {
    label: 'Scenario 02 - Controlled Blasting & Misfire Protocol',
    short: 'S02',
  },
  AR_PPE_INSPECTION: {
    label: 'AR - PPE & Hazard Sign Inspection',
    short: 'AR',
  },
  LEGACY_CLIENT: { label: 'Legacy client submission', short: 'LEGACY' },
  UNKNOWN: { label: 'Unclassified session', short: 'N/A' },
};

const severityStyles = {
  success: 'bg-emerald-950/60 text-[#4ADE80] border-emerald-700/50',
  warning: 'bg-amber-950/50 text-[#FFD966] border-amber-700/50',
  danger: 'bg-red-950/50 text-[#F87171] border-red-700/50',
  info: 'bg-slate-900/60 text-slate-300 border-slate-700/60',
};

function formatElapsed(seconds) {
  const total = Math.max(0, Math.round(Number(seconds) || 0));
  const mins = Math.floor(total / 60);
  const secs = total % 60;
  return `+${mins.toString().padStart(2, '0')}:${secs.toString().padStart(2, '0')}`;
}

function formatDate(value) {
  if (!value) return 'N/A';
  const d = new Date(value);
  if (Number.isNaN(d.getTime())) return String(value);
  return new Intl.DateTimeFormat('en-US', {
    day: '2-digit',
    month: 'short',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
    hour12: true,
  }).format(d);
}

export default function SessionDetailModal({ session, apiBaseUrl, authToken, onClose }) {
  const [detail, setDetail] = useState(session);
  const [loading, setLoading] = useState(false);
  const [loadError, setLoadError] = useState(null);

  const dialog = React.useRef(null);
  const [copyLabel, setCopyLabel] = useState('Copy ID');
  const { counts, points, possible } = summarize(detail);
  const identifier = session?.sessionId || session?._id;

  useEffect(() => {
    if (!identifier) return;
    let cancelled = false;

    const load = async () => {
      setLoading(true);
      try {
        const res = await axios.get(`${apiBaseUrl}/api/sessions/${encodeURIComponent(identifier)}`, {
          headers: authToken ? { Authorization: `Bearer ${authToken}` } : undefined,
          timeout: 6000,
        });
        if (!cancelled && res.data?.data) setDetail(res.data.data);
      } catch {
        if (!cancelled) setLoadError('Showing summary data only - full telemetry unavailable.');
      } finally {
        if (!cancelled) setLoading(false);
      }
    };

    load();
    return () => {
      cancelled = true;
    };
  }, [identifier, apiBaseUrl, authToken]);

  useEffect(() => {
    const panel = dialog.current;
    panel.showModal();
    return () => panel.close();
  }, []);

  const view = useMemo(() => {
    const total = Number(detail.totalAnswered) || 0;
    const score = Number(detail.score) || 0;
    const percentage =
      detail.percentage !== undefined && detail.percentage !== null
        ? Number(detail.percentage)
        : total > 0
          ? Math.round((score / total) * 1000) / 10
          : 0;
    const passMark = detail.passMark !== undefined && detail.passMark !== null ? Number(detail.passMark) : 0.7;
    const passed = typeof detail.passed === 'boolean' ? detail.passed : percentage >= passMark * 100;
    const scenario = SCENARIO_META[detail.scenario] || {
      label: detail.scenarioTitle || detail.scenario || 'Training session',
      short: 'N/A',
    };
    const events = Array.isArray(detail.events) ? detail.events : [];
    const competencies = Array.isArray(detail.competencies) ? detail.competencies : [];

    return {
      total,
      score,
      percentage,
      passMark,
      passed,
      scenario,
      events,
      competencies,
      status: detail.status || (passed ? 'completed' : 'completed'),
    };
  }, [detail]);

  const reportUrl = `${apiBaseUrl}/api/sessions/${encodeURIComponent(identifier)}/report.pdf${
    authToken ? `?token=${encodeURIComponent(authToken)}` : ''
  }`;

  return (
    <dialog ref={dialog} onCancel={onClose} aria-label="Session details"
      className="ml-auto mr-0 my-0 w-full max-w-3xl max-h-none h-dvh bg-[#090b10] text-slate-100 backdrop:bg-black/55"
      onClick={event => { if (event.target === event.currentTarget) onClose(); }}>
      <div className="min-h-full">
        {/* Header */}
        <div className="p-5 border-b border-[#232b3d] bg-gradient-to-r from-[#121622] via-[#141a26] to-[#121622] flex flex-wrap items-start justify-between gap-4">
          <div className="min-w-0">
            <div className="flex items-center gap-2 text-[13px] font-mono  text-slate-400">
              <ShieldCheck className="w-3.5 h-3.5 text-[#FFD966]" />
              Session details
              {loading && <Loader2 className="w-3 h-3 animate-spin text-[#38BDF8]" />}
            </div>
            <h2 className="uppercase mt-1 text-lg sm:text-2xl font-semibold font-mono text-slate-100 break-words">
              {detail.traineeId || 'Unknown'} · {formatDate(detail.startedAt || detail.timestamp).split(',').slice(0,2).join(',')}
            </h2>
            <p className="text-xs font-mono text-slate-400 mt-1">{view.scenario.label}</p>
          </div>

          <div className="flex items-center gap-2 shrink-0">
            <a
              href={reportUrl}
              target="_blank"
              rel="noreferrer"
              className="flex items-center gap-2 px-3 py-2 rounded-md bg-[#FFD966] hover:bg-[#ffe38a] text-black text-xs font-mono font-bold shadow-md transition-colors"
            >
              <FileDown className="w-4 h-4" />
              Download PDF
            </a>
            <button
              type="button"
              onClick={onClose}
              className="p-2 rounded-md bg-[#202630] border border-[#2b3548] text-slate-400 hover:text-slate-100 transition-colors"
              aria-label="Close"
            >
              <X className="w-4 h-4" />
            </button>
          </div>
        </div>

        {loadError && (
          <div className="px-5 py-2 border-b border-amber-700/40 bg-amber-950/30 text-amber-300 text-xs font-mono">
            {loadError}
          </div>
        )}

        <div className="px-5 pt-4 flex flex-wrap items-center gap-3 text-sm">
          <code className="break-all text-slate-300">{identifier}</code>
          <button className="text-[#FFD966] py-2" onClick={async () => {
            try {
              await navigator.clipboard.writeText(identifier);
              setCopyLabel('Copied');
            } catch { setCopyLabel('Select the ID to copy'); }
          }}>{copyLabel}</button>
        </div>
        <div className="p-5 grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-3 gap-3 border-b border-[#232b3d]">
          <MetaTile icon={User} label="Trainee" value={detail.traineeId || 'Unknown'} />
          <MetaTile
            icon={detail.mode === 'AR' ? Smartphone : Glasses}
            label="Mode"
            value={detail.mode || 'VR'}
          />
          <MetaTile icon={CalendarDays} label="Started" value={formatDate(detail.startedAt || detail.timestamp)} />
          <MetaTile icon={Clock} label="Duration" value={formatDuration(detail.durationSeconds)} />
          <MetaTile icon={Cpu} label="Device" value={detail.deviceModel || 'Unknown'} />
          <MetaTile icon={Activity} label="Status" value={statuses[view.status] || view.status} />
        </div>

        {detail.trainingSession ? (
          <div className="p-5 space-y-3 border-b border-[#232b3d]">
            <h3 className="text-sm font-bold font-mono">Scenario attempts</h3>
            <p className="text-sm text-slate-300">
              {counts.passed || 0} passed · {counts.failed || 0} failed · {counts.abandoned || 0} ended early · {counts.in_progress || 0} in progress
              {counts.unscored ? ' · ' + counts.unscored + ' unscored' : ''}
              <br/>Combined score {possible ? points + ' / ' + possible : '—'}
            </p>
            {!detail.attempts?.length && <p className="text-sm text-slate-400">No runs recorded yet.</p>}
            {detail.attempts?.map((attempt, index) => (
              <details key={attempt.sessionId} className="rounded-lg border border-[#232b3d] p-3">
                <summary className="cursor-pointer text-sm">
                  {index + 1}. {attempt.scenarioTitle || attempt.scenario} · {attempt.mode} ·{' '}
                  {attempt.status === 'completed'
                    ? !attempt.totalAnswered ? 'Unscored' : `${result(attempt) === 'passed' ? 'Passed' : 'Failed'} (${attempt.score}/${attempt.totalAnswered})`
                    : attempt.status === 'abandoned' ? 'Ended early' : 'In progress'}
                </summary>
                <div className="mt-3 space-y-2 text-sm text-slate-300">
                  <p>{formatDate(attempt.startedAt)} · {formatDuration(attempt.durationSeconds)}</p>
                  {attempt.status === 'completed' && <p>Pass mark {Math.round(attempt.passMark * 100)}%</p>}
                  {attempt.outcomeSummary && <p>{attempt.outcomeSummary}</p>}
                  {attempt.competencies?.map((competency, position) => (
                    <p key={position}>{competency.title || competency.code} · {competency.points}/{competency.maxPoints}</p>
                  ))}
                  {attempt.events?.map((event) => (
                    <p key={event.eventId}>{formatElapsed(event.elapsedSeconds)} · {event.title || event.type}{event.detail && ` · ${event.detail}`}</p>
                  ))}
                </div>
              </details>
            ))}
          </div>
        ) : <>
        {/* Result summary */}
        <div className="p-5 grid grid-cols-1 md:grid-cols-4 gap-3 border-b border-[#232b3d]">
          {view.status !== 'completed' || !view.total ? <>
            <SummaryTile label="Score" value="—" />
            <SummaryTile label="Outcome" value={view.status === 'completed' ? 'Unscored' : statuses[view.status]} />
          </> : <>
          <SummaryTile label="Score" value={`${view.score} / ${view.total}`} />
          <SummaryTile label="Percentage" value={`${view.percentage}%`} accent={view.passed ? '#4ADE80' : '#F87171'} />
          <SummaryTile label="Pass Mark" value={`${Math.round(view.passMark * 100)}%`} />
          <div
            className={`rounded-lg border p-3 flex flex-col justify-center ${
              view.passed
                ? 'bg-emerald-950/40 border-emerald-700/50 text-[#4ADE80]'
                : 'bg-red-950/30 border-red-700/50 text-[#F87171]'
            }`}
          >
            <span className="text-xs font-mono  opacity-80">Outcome</span>
            <span className="text-lg font-semibold font-mono flex items-center gap-2">
              {view.passed ? <CheckCircle2 className="w-4 h-4" /> : <AlertTriangle className="w-4 h-4" />}
              {view.passed ? 'Passed' : 'Failed'}
            </span>
          </div></>}
        </div>

        {detail.outcomeSummary && (
          <div className="px-5 py-3 border-b border-[#232b3d] text-xs sm:text-sm font-mono text-slate-300">
            <span className="text-slate-400  mr-2">Assessor summary:</span>
            {detail.outcomeSummary}
          </div>
        )}

        {/* Competencies */}
        <div className="p-5 border-b border-[#232b3d]">
          <h3 className="text-sm font-bold font-mono text-slate-100 flex items-center gap-2 mb-3">
            <ListChecks className="w-4 h-4 text-[#FFD966]" />
            COMPETENCY BREAKDOWN
            <span className="text-slate-400 font-normal">({view.competencies.length})</span>
          </h3>

          {view.competencies.length === 0 ? (
            <p className="text-xs font-mono text-slate-400">No competency rows were recorded for this session.</p>
          ) : (
            <div className="overflow-x-auto rounded-lg border border-[#232b3d]">
              <table className="w-full text-left text-xs font-mono">
                <thead className="bg-[#0b0e14] text-slate-400 ">
                  <tr>
                    <th className="py-2 px-3">Code</th>
                    <th className="py-2 px-3">Competency</th>
                    <th className="py-2 px-3">Result</th>
                    <th className="py-2 px-3">Points</th>
                    <th className="py-2 px-3">Note</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#1e2535]">
                  {view.competencies.map((c, i) => (
                    <tr key={`${c.code || 'c'}-${i}`} className="hover:bg-[#151b28]/70">
                      <td className="py-2 px-3 text-slate-400">{c.code || '-'}</td>
                      <td className="py-2 px-3 text-slate-200 font-semibold">{c.title || '-'}</td>
                      <td className="py-2 px-3">
                        <span
                          className={`inline-flex px-2 py-0.5 rounded text-xs font-bold border ${
                            c.correct ? severityStyles.success : severityStyles.danger
                          }`}
                        >
                          {c.correct ? 'PASS' : 'FAIL'}
                        </span>
                      </td>
                      <td className="py-2 px-3 text-slate-300">
                        {Number(c.points) || 0} / {Number(c.maxPoints) || 0}
                      </td>
                      <td className="py-2 px-3 text-slate-400 max-w-[320px]">{c.note || '-'}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>

        {/* Event timeline */}
        <div className="p-5">
          <h3 className="text-sm font-bold font-mono text-slate-100 flex items-center gap-2 mb-3">
            <Clock className="w-4 h-4 text-[#38BDF8]" />
            EVENT TIMELINE
            <span className="text-slate-400 font-normal">({view.events.length})</span>
          </h3>

          {view.events.length === 0 ? (
            <p className="text-xs font-mono text-slate-400">No telemetry events were logged for this session.</p>
          ) : (
            <div className="space-y-2 max-h-80 overflow-y-auto pr-1">
              {view.events.map((e, i) => (
                <div
                  key={e.eventId || `${i}`}
                  className="flex items-start gap-3 p-2.5 rounded-lg bg-[#121622] border border-[#232b3d]"
                >
                  <span className="text-xs font-mono text-slate-400 whitespace-nowrap pt-0.5 w-14">
                    {formatElapsed(e.elapsedSeconds)}
                  </span>
                  <span
                    className={`shrink-0 mt-0.5 px-2 py-0.5 rounded text-[9px] font-bold border ${
                      severityStyles[e.severity] || severityStyles.info
                    }`}
                  >
                    {e.type || 'event'}
                  </span>
                  <div className="min-w-0">
                    <div className="text-xs font-semibold text-slate-200">{e.title || 'Event'}</div>
                    {e.detail && <div className="text-[13px] text-slate-400 mt-0.5 break-words">{e.detail}</div>}
                  </div>
                  {Number(e.points) > 0 && (
                    <span className="ml-auto text-xs font-mono text-[#4ADE80] whitespace-nowrap">
                      +{e.points}
                    </span>
                  )}
                </div>
              ))}
            </div>
          )}
        </div>
        </>}
      </div>
    </dialog>
  );
}

function MetaTile({ icon: Icon, label, value }) {
  return (
    <div className="rounded-lg bg-[#121622] border border-[#232b3d] p-3 min-w-0">
      <div className="flex items-center gap-1.5 text-xs font-mono  text-slate-400">
        <Icon className="w-3 h-3" />
        {label}
      </div>
      <div className="mt-1 text-xs font-mono font-semibold text-slate-200 break-words" title={value}>
        {value}
      </div>
    </div>
  );
}

function SummaryTile({ label, value, accent }) {
  return (
    <div className="rounded-lg bg-[#121622] border border-[#232b3d] p-3">
      <span className="text-xs font-mono  text-slate-400">{label}</span>
      <div className="text-xl font-semibold font-mono" style={{ color: accent || '#E2E8F0' }}>
        {value}
      </div>
    </div>
  );
}
