import { useState } from 'react';
import {
  Radar,
  RadarChart,
  PolarAngleAxis,
  PolarGrid,
  PolarRadiusAxis,
  LineChart,
  Line,
  Tooltip,
  ResponsiveContainer,
  XAxis,
  YAxis,
} from 'recharts';
import { metrics, scenarios, result, formatDuration, outcomeLabels } from '../sessions';
import { Competencies } from './Monitor';
import { dayString } from '../sessions';

const pct = (n) => (n == null ? '—' : n + '%');
const score = (a) => Number(a.percentage ?? (100 * a.score) / a.totalAnswered);
const duration = (items) => items.reduce((total, a) => total + Number(a.durationSeconds || 0), 0);
function Summary({ items }) {
  const stats = metrics(items);
  return (
    <>
      <span>{items.length} attempts</span>
      <span>{stats.completed} completed</span>
      <span>{pct(stats.rate)} pass rate</span>
      <span>{pct(stats.average)} avg.</span>
    </>
  );
}

function RadarView({ data }) {
  return (
    <ResponsiveContainer width="100%" height={260}>
      <RadarChart data={data} outerRadius="66%">
        <PolarGrid stroke="#657186" />
        <PolarAngleAxis
          dataKey="name"
          tickFormatter={(name) => (name.length > 12 ? name.slice(0, 10) + '…' : name)}
          tick={{ fill: 'var(--muted)', fontSize: 11 }}
        />
        <PolarRadiusAxis domain={[0, 100]} tick={false} />
        <Radar dataKey="accuracy" stroke="#50d4a1" fill="#50d4a1" fillOpacity={0.28} />
        <Tooltip contentStyle={{ background: 'var(--card)' }} formatter={pct} />
      </RadarChart>
    </ResponsiveContainer>
  );
}

function Profile({ rows, profile, all, token, open, select }) {
  const items = rows.flatMap((r) => r.attempts);
  const data = items
    .filter((a) => ['passed', 'failed'].includes(result(a)))
    .sort((a, b) => new Date(a.startedAt || a.timestamp) - new Date(b.startedAt || b.timestamp))
    .map((a, i) => ({ attempt: i + 1, score: Math.round(score(a)) }));
  return (
    <div className="stack">
      <section>
        <div className="line">
          <h2>{profile}</h2>
          <button onClick={() => select('')}>All trainees →</button>
        </div>
        <div className="data-row">
          <Summary items={items} />
        </div>
        <p>
          {formatDuration(duration(items.filter((a) => a.status !== 'in_progress')))} recorded training time ·
          Group average {pct(metrics(all).average)}
        </p>
        <h3>Score by completed attempt</h3>
        {data.length ? (
          <ResponsiveContainer width="100%" height={210}>
            <LineChart data={data} margin={{ right: 20, top: 12 }}>
              <XAxis dataKey="attempt" stroke="var(--muted)" />
              <YAxis width={48} domain={[0, 100]} unit="%" stroke="var(--muted)" />
              <Line dataKey="score" stroke="#50d4a1" strokeWidth={3} />
              <Tooltip
                contentStyle={{ background: 'var(--card)' }}
                formatter={pct}
                labelFormatter={(n) => 'Attempt ' + n}
              />
            </LineChart>
          </ResponsiveContainer>
        ) : (
          <small>No scored attempts</small>
        )}
        {[...new Set(items.map((a) => a.scenario))].map((key) => (
          <div className="data-row" key={key || 'unknown'}>
            <b>{scenarios[key] || key || 'Unclassified'}</b>
            <Summary items={items.filter((a) => a.scenario === key)} />
          </div>
        ))}
      </section>
      <Competencies rows={rows} token={token} RadarView={RadarView} />
      <section>
        <h2>Attempt history</h2>
        <small>Open an attempt for session details and PDF download.</small>
        {rows.map((r) =>
          r.attempts.map((a, i) => (
            <button className="data-row" key={a.sessionId || r.sessionId + i} onClick={() => open(r)}>
              <span>{dayString(r.date)}</span>
              <b>{scenarios[a.scenario] || a.scenarioTitle || a.scenario}</b>
              <span>{outcomeLabels[result(a)]}</span>
              <span>{['passed', 'failed'].includes(result(a)) ? pct(Math.round(score(a))) : '—'} ↗</span>
            </button>
          )),
        )}
      </section>
    </div>
  );
}

function Comparison({ sessions }) {
  const dates = sessions
    .map((r) => dayString(r.date))
    .filter(Boolean)
    .sort();
  const [ranges, setRanges] = useState([
    [dates[0], dates[0]],
    [dates.at(-1), dates.at(-1)],
  ]);
  return (
    <section>
      <h2>Compare periods</h2>
      <small>Uses all loaded dates for the selected mode and scenario.</small>
      {ranges.map(([start, end], i) => {
        const items = sessions
          .filter((r) => dayString(r.date) >= start && dayString(r.date) <= end)
          .flatMap((r) => r.attempts);
        return (
          <div className="data-row" key={i}>
            {ranges[i].map((value, j) => (
              <label key={j}>
                {j ? 'To' : 'From'}
                <input
                  type="date"
                  aria-label={'Period ' + (i + 1) + (j ? ' end' : ' start')}
                  value={value || ''}
                  onChange={(e) =>
                    setRanges(
                      ranges.map((pair, k) =>
                        k !== i ? pair : pair.map((v, l) => (l === j ? e.target.value : v)),
                      ),
                    )
                  }
                />
              </label>
            ))}
            {!start || !end || start > end ? <span>Choose a valid range</span> : <Summary items={items} />}
          </div>
        );
      })}
    </section>
  );
}

function Calendar({ rows, zoom }) {
  const days = new Map();
  for (const row of rows)
    if (row.date) {
      const day = dayString(row.date);
      days.set(day, (days.get(day) || 0) + row.attempts.length);
    }
  const months = [...new Set([...days.keys()].sort().map((day) => day.slice(0, 7)))];
  const [selection, setSelection] = useState('');
  const month = months.includes(selection) ? selection : months.at(-1);
  if (!month) return null;
  const first = new Date(month + '-01T00:00:00');
  const length = new Date(first.getFullYear(), first.getMonth() + 1, 0).getDate();
  const max = Math.max(...days.values(), 1);
  return (
    <section>
      <div className="line">
        <h2>Daily attempts</h2>
        <select aria-label="Month" value={month} onChange={(e) => setSelection(e.target.value)}>
          {months.map((m) => (
            <option key={m}>{m}</option>
          ))}
        </select>
      </div>
      <div className="calendar">
        {['Su', 'Mo', 'Tu', 'We', 'Th', 'Fr', 'Sa'].map((d) => (
          <small key={d}>{d}</small>
        ))}
        {Array.from({ length }, (_, i) => {
          const day = month + '-' + String(i + 1).padStart(2, '0');
          const n = days.get(day) || 0;
          return (
            <button
              key={day}
              title={day + ' · ' + n + ' attempts'}
              disabled={!n}
              onClick={() => zoom(day, day)}
              style={{
                gridColumnStart: i ? undefined : first.getDay() + 1,
                background: n ? 'rgba(32,180,137,' + (0.18 + 0.65 * Math.sqrt(n / max)) + ')' : undefined,
              }}
            >
              {i + 1}
              <small>{n || '–'}</small>
            </button>
          );
        })}
      </div>
    </section>
  );
}

export default function Explore({
  view,
  rows,
  attempts,
  groups,
  profile,
  select,
  open,
  token,
  drill,
  zoom,
  sessions,
}) {
  const [query, setQuery] = useState('');
  const people = new Map();
  for (const row of rows) {
    const name = row.traineeId || 'Unknown';
    if (!people.has(name)) people.set(name, []);
    people.get(name).push(row);
  }
  if (view === 'Trainees' && profile && people.has(profile))
    return (
      <Profile
        key={profile}
        profile={profile}
        select={select}
        rows={people.get(profile)}
        all={attempts}
        token={token}
        open={open}
      />
    );
  if (view === 'Trainees' || view === 'Scenarios') {
    const matrix = view === 'Scenarios';
    const keys = Object.keys(groups);
    return (
      <section>
        <div className="line">
          <h2>{matrix ? 'Pass rate by trainee' : 'Trainee profiles'}</h2>
          <input
            type="search"
            placeholder="Find trainee"
            aria-label="Find trainee"
            value={query}
            onChange={(e) => setQuery(e.target.value)}
          />
        </div>
        {matrix && (
          <small>Each cell shows pass rate and passed / scored attempts. Select a cell for sessions.</small>
        )}
        <div className="matrix-wrap">
          <div className="matrix" style={{ minWidth: matrix ? 140 * (keys.length + 1) : 0 }}>
            {matrix && (
              <div className="data-row">
                <b>Trainee</b>
                {keys.map((k) => (
                  <b key={k}>{scenarios[k] || k}</b>
                ))}
              </div>
            )}
            {[...people]
              .filter(([name]) => name.toLowerCase().includes(query.toLowerCase()))
              .map(([name, list]) => {
                const items = list.flatMap((r) => r.attempts);
                return matrix ? (
                  <div key={name} className="data-row">
                    <button onClick={() => select(name)}>{name} ↗</button>
                    {keys.map((k) => {
                      const subset = items.filter((a) => (a.scenario || 'UNKNOWN') === k);
                      const { passed, rate, scored } = metrics(subset);
                      return (
                        <button
                          key={k}
                          disabled={!subset.length}
                          onClick={() => drill({ trainee: name, scenario: k })}
                          style={{
                            background:
                              rate == null ? 'transparent' : 'rgba(32,185,139,' + (0.08 + rate * 0.004) + ')',
                          }}
                        >
                          {pct(rate)}{' '}
                          <small>
                            {passed} / {scored}
                          </small>
                        </button>
                      );
                    })}
                  </div>
                ) : (
                  <button className="data-row" key={name} onClick={() => select(name)}>
                    <b>{name} ↗</b>
                    <Summary items={items} />
                  </button>
                );
              })}
            {![...people.keys()].some((name) => name.toLowerCase().includes(query.toLowerCase())) && (
              <p>No matching trainees</p>
            )}
          </div>
        </div>
      </section>
    );
  }
  const stats = metrics(attempts);
  const bins = [0, 20, 40, 60, 80].map(
    (min) =>
      attempts.filter(
        (a) =>
          ['passed', 'failed'].includes(result(a)) && score(a) >= min && (min === 80 || score(a) < min + 20),
      ).length,
  );
  return (
    <div className="stack">
      <div className="split">
        <section>
          <h2>Training funnel</h2>
          {Object.entries({ Started: attempts.length, Completed: stats.completed, Passed: stats.passed }).map(
            ([label, n]) => (
              <div className="bar-line" key={label}>
                {label}
                <progress value={n} max={attempts.length || 1} />
                <b>{n}</b>
              </div>
            ),
          )}
          <h2>Score distribution</h2>
          {bins.map((n, i) => (
            <div className="bar-line" key={i}>
              {i * 20}–{i === 4 ? '100' : '<' + (i + 1) * 20}%
              <progress value={n} max={Math.max(...bins, 1)} />
              <b>{n}</b>
            </div>
          ))}
        </section>
        <Calendar rows={rows} zoom={zoom} />
      </div>
      <section>
        <h2>Mode comparison</h2>
        {['VR', 'AR'].map((mode) => {
          const items = attempts.filter((a) => a.mode === mode);
          const completed = items.filter((a) => !a.status || a.status === 'completed');
          return (
            <div className="data-row" key={mode}>
              <b>{mode}</b>
              <Summary items={items} />
              <small>
                {items.length ? pct(Math.round((completed.length * 100) / items.length)) : '—'} completion ·{' '}
                {formatDuration(duration(completed))} completed time
              </small>
            </div>
          );
        })}
      </section>
      {sessions.length > 0 && <Comparison sessions={sessions} />}
    </div>
  );
}
