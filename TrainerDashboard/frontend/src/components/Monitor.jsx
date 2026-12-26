import { useEffect, useState } from 'react';
import axios from 'axios';
import { API_BASE_URL, authHeaders } from '../auth';
import { formatDuration, scenarios } from '../sessions';

function useDetails(ids, token, refresh) {
  const [state, setState] = useState({ records: [], failed: 0 });
  const key = JSON.stringify(ids);
  useEffect(() => {
    const controller = new AbortController();
    const queue = JSON.parse(key);
    const records = [];
    let failed = 0;
    async function worker() {
      while (queue.length && !controller.signal.aborted) {
        const id = queue.shift();
        try {
          const response = await axios.get(API_BASE_URL + '/api/sessions/' + encodeURIComponent(id), {
            headers: authHeaders(token),
            signal: controller.signal,
            timeout: 10000,
          });
          records.push(response.data.data);
        } catch {
          failed++;
        }
      }
    }
    Promise.all([worker(), worker(), worker()]).then(() => {
      if (!controller.signal.aborted) setState({ records, failed, key });
    });
    return () => controller.abort();
  }, [key, token, refresh]);
  return state.key === key ? state : { records: [], failed: 0, loading: true };
}

export function Competencies({ rows, token, RadarView }) {
  const ids = rows.map((r) => r.sessionId || r._id);
  const { records, failed, loading } = useDetails(ids, token);
  const allowed = new Set(rows.flatMap((r) => r.attempts.map((a) => a.sessionId || a._id)));
  const skills = new Map();
  for (const record of records) {
    for (const a of record.trainingSession ? record.attempts || [] : [record]) {
      if (!allowed.has(a.sessionId || a._id) || a.status !== 'completed') continue;
      for (const c of a.competencies || []) {
        const name = c.title || c.code;
        if (!name) continue;
        const skill = skills.get(name) || { name, total: 0, misses: 0 };
        skill.total++;
        if (!c.correct) skill.misses++;
        skills.set(name, skill);
      }
    }
  }
  const data = Array.from(skills.values(), (s) => ({
    ...s,
    accuracy: Math.round(100 * (1 - s.misses / s.total)),
  })).sort((a, b) => b.misses - a.misses);
  return (
    <section>
      <h2>Competency accuracy</h2>
      {loading ? (
        <p>Loading recorded checks…</p>
      ) : !data.length ? (
        <p>No competency checks recorded for these attempts.</p>
      ) : (
        <>
          {data.length >= 3 && <RadarView data={data.slice(0, 8)} />}
          {data.map((s) => (
            <div className="data-row" key={s.name}>
              <span>{s.name}</span>
              <small>
                {s.misses} missed of {s.total}
              </small>
              <b>{s.accuracy}%</b>
            </div>
          ))}
        </>
      )}
      {failed > 0 && <small>{failed} session details unavailable</small>}
    </section>
  );
}

function EventFeed({ row, token, updated, open }) {
  const { records, failed, loading } = useDetails([row.sessionId || row._id], token, updated);
  const record = records[0];
  const events = (record?.trainingSession ? record.attempts || [] : [record])
    .flatMap((a) => a?.events || [])
    .sort((a, b) => new Date(b.at) - new Date(a.at));
  const last = events[0]?.at || row.startedAt || row.timestamp;
  return (
    <section>
      <div className="line">
        <h2>{row.traineeId} · Recent events</h2>
        <button onClick={() => open(row)}>Session details →</button>
      </div>
      {loading ? (
        <p>Loading events…</p>
      ) : failed ? (
        <p>Event feed unavailable</p>
      ) : (
        <>
          {last && updated - new Date(last) > 900000 && (
            <p className="warning">No recorded activity in the last 15 minutes</p>
          )}
          {!events.length && <p>No events recorded yet</p>}
          {events.slice(0, 10).map((e) => (
            <div className="data-row" key={e.eventId}>
              <span>
                {e.title || e.type}
                <small>{e.detail}</small>
              </span>
              <small>{new Date(e.at).toLocaleString()}</small>
            </div>
          ))}
        </>
      )}
    </section>
  );
}

export default function Monitor({ rows, token, updated, open, error }) {
  const [choice, setChoice] = useState('');
  const [now, setNow] = useState(Date.now);
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(timer);
  }, []);
  const live = rows.filter((r) => r.status === 'in_progress');
  const selected = live.find((r) => r.sessionId === choice) || live[0];
  return (
    <div className="stack">
      <section>
        <div className="line">
          <h2>In progress · {live.length}</h2>
          <span className={error ? 'warning' : 'poll'}>{error ? 'Sync unavailable' : 'Sync every 5s'}</span>
        </div>
        <small>Elapsed time since start. Session status reflects the latest upload.</small>
        {!live.length && <p>No sessions in progress</p>}
        {live.map((row) => {
          const active = row.attempts.findLast((a) => a.status === 'in_progress');
          const duration = Math.max(0, Math.floor((now - new Date(row.startedAt || row.timestamp)) / 1000));
          return (
            <button
              className="data-row"
              key={row.sessionId}
              aria-pressed={row === selected}
              onClick={() => setChoice(row.sessionId)}
            >
              <b>{row.traineeId}</b>
              <span>
                {active
                  ? scenarios[active.scenario] || active.scenarioTitle || active.scenario
                  : 'Awaiting attempt'}
                <small>
                  {active?.mode || row.mode} · {active?.deviceModel || row.deviceModel || 'Unknown device'}
                </small>
              </span>
              <time>
                {Number.isFinite(duration)
                  ? [Math.floor(duration / 3600), Math.floor(duration / 60) % 60, duration % 60]
                      .map((n) => String(n).padStart(2, '0'))
                      .join(':')
                  : formatDuration(row.durationSeconds)}
              </time>
            </button>
          );
        })}
      </section>
      {selected && (
        <EventFeed key={selected.sessionId} row={selected} token={token} updated={updated} open={open} />
      )}
    </div>
  );
}
