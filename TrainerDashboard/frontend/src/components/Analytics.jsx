import { dayString } from '../sessions';
import { Maximize2, Minimize2 } from 'lucide-react';
import { useState, useEffect, useRef } from 'react';
import {
  ReferenceArea,
  Bar,
  BarChart,
  CartesianGrid,
  Line,
  LineChart,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts';
import { metrics, result, scenarios, outcomeLabels } from '../sessions';

const colors = {
  passed: '#50d4a1',
  failed: '#ff8086',
  abandoned: '#8592aa',
  in_progress: '#65baff',
  unscored: '#ba9cec',
};
const shortDate = new Intl.DateTimeFormat(undefined, { month: 'short', day: 'numeric' });
const fullDate = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium' });
const axis = { tick: { fill: '#aab5c5', fontSize: 11 }, tickLine: false, axisLine: false };

// Calendar-day indices keep local dates consecutive across daylight saving changes.
function dayIndex(date) {
  return Date.UTC(date.getFullYear(), date.getMonth(), date.getDate()) / 86400000;
}

function localDate(day) {
  const utc = new Date(day * 86400000);
  return new Date(utc.getUTCFullYear(), utc.getUTCMonth(), utc.getUTCDate());
}

function timeline(rows, period, updated) {
  const dated = rows.filter((row) => row.date && row.attempts.length);
  if (!dated.length) return [];
  const days = dated.map((row) => dayIndex(row.date));
  const last = period ? dayIndex(updated) : Math.max(...days);
  const first = period ? last - Number(period) + 1 : Math.min(...days);
  const size = Math.ceil((last - first + 1) / 31);
  const buckets = [];
  for (let day = first; day <= last; day += size) {
    const start = localDate(day);
    const end = localDate(Math.min(day + size - 1, last));
    buckets.push({ start, end, label: shortDate.format(start), items: [] });
  }
  dated.forEach((row, index) =>
    buckets[Math.floor((days[index] - first) / size)]?.items.push(...row.attempts),
  );
  return buckets.map((bucket) => {
    const counts = Object.fromEntries(Object.keys(colors).map((key) => [key, 0]));
    for (const item of bucket.items) counts[result(item)]++;
    return { ...bucket, ...counts, ...metrics(bucket.items) };
  });
}

function ChartTip({ active, payload }) {
  const point = payload?.[0]?.payload;
  if (!active || !point) return null;
  return (
    <div className="chart-tip">
      <b>
        {fullDate.format(point.start)}
        {+point.start !== +point.end && ' – ' + fullDate.format(point.end)}
      </b>
      <div>{point.items.length} attempts</div>
      {Object.entries(outcomeLabels).map(
        ([key, label]) =>
          point[key] > 0 && (
            <div key={key} style={{ color: colors[key] }}>
              {label} · {point[key]}
            </div>
          ),
      )}
      {point.scored > 0 && (
        <div>
          {point.rate}% passed · {point.average}% avg. score
        </div>
      )}
    </div>
  );
}

function Trend({ rows, period, updated, attempts, drill, zoom }) {
  const [hidden, setHidden] = useState([]);
  const [large, setLarge] = useState(false);
  const [selection, setSelection] = useState(null);
  const dragging = useRef(false);
  const pressed = useRef(null);
  function press(e) {
    const { bucket, outcome } = e.target.dataset;
    pressed.current = outcome && e.button === 0 ? { bucket, outcome, x: e.clientX, y: e.clientY } : null;
  }
  function activate(e) {
    const start = pressed.current;
    pressed.current = null;
    if (!start || Math.hypot(e.clientX - start.x, e.clientY - start.y) > 5) return;
    const point = data[start.bucket];
    if (!point) return;
    zoom(dayString(point.start), dayString(point.end));
    setLarge(false);
    drill({ outcome: start.outcome });
  }
  useEffect(() => {
    function reset(e) {
      if (e.key === 'Escape') {
        setLarge(false);
        setSelection(null);
      }
    }
    document.addEventListener('keydown', reset);
    return () => document.removeEventListener('keydown', reset);
  }, []);
  function toggle(key) {
    const visible = performance ? ['average', 'rate'] : keys;
    if (!hidden.includes(key) && visible.filter((k) => !hidden.includes(k)).length === 1) {
      setHidden(hidden.filter((k) => !visible.includes(k)));
      return;
    }
    setHidden(hidden.includes(key) ? hidden.filter((v) => v !== key) : [...hidden, key]);
  }
  function begin(e) {
    dragging.current = false;
    if (e.activeTooltipIndex != null) setSelection([+e.activeTooltipIndex, +e.activeTooltipIndex]);
  }
  function move(e) {
    if (selection && e.activeTooltipIndex != null) {
      const index = +e.activeTooltipIndex;
      dragging.current = index !== selection[0];
      setSelection([selection[0], index]);
    }
  }
  function release() {
    if (selection && dragging.current) {
      zoom(dayString(data[Math.min(...selection)].start), dayString(data[Math.max(...selection)].end));
    }
    setSelection(null);
  }
  const [performance, setPerformance] = useState(false);
  const data = timeline(rows, period, updated);
  const totals = Object.fromEntries(
    Object.keys(colors).map((key) => [key, attempts.filter((a) => result(a) === key).length]),
  );
  const keys = Object.keys(colors).filter((key) => totals[key]);
  const Chart = performance ? LineChart : BarChart;
  const scored = data.filter((d) => d.scored);
  const multiDay = data.length && +data[0].start !== +data[0].end;
  return (
    <section className={large ? 'trend enlarged' : 'trend'}>
      <div className="line">
        <h2>Training activity</h2>
        <button
          className="enlarge"
          aria-label={large ? 'Restore chart' : 'Expand chart'}
          onClick={() => setLarge(!large)}
        >
          {large ? <Minimize2 size={17} /> : <Maximize2 size={17} />}
        </button>
        <div className="switcher">
          <button aria-pressed={!performance} onClick={() => setPerformance(false)}>
            Attempts
          </button>
          <button aria-pressed={performance} onClick={() => setPerformance(true)}>
            Performance
          </button>
        </div>
      </div>
      <div className="legend">
        {performance ? (
          <>
            <button aria-pressed={!hidden.includes('average')} onClick={() => toggle('average')}>
              <i style={{ background: '#FFD966' }} />
              Average score
            </button>
            <button aria-pressed={!hidden.includes('rate')} onClick={() => toggle('rate')}>
              <i style={{ background: colors.passed }} />
              Pass rate
            </button>
          </>
        ) : (
          keys.map((key) => (
            <button key={key} aria-pressed={!hidden.includes(key)} onClick={() => toggle(key)}>
              <i style={{ background: colors[key] }} />
              {outcomeLabels[key]} <b>{totals[key]}</b>
            </button>
          ))
        )}
      </div>
      <div
        className="plot"
        onPointerDownCapture={press}
        onPointerUpCapture={activate}
        onPointerCancel={() => {
          pressed.current = null;
        }}
      >
        {(!performance && data.length) || (performance && scored.length) ? (
          <ResponsiveContainer width="100%" height="100%">
            <Chart
              onMouseDown={begin}
              onMouseMove={move}
              onMouseUp={release}
              onMouseLeave={() => setSelection(null)}
              data={data}
              margin={{ top: 8, right: 16, left: 0, bottom: 0 }}
            >
              <CartesianGrid vertical={false} stroke="#303845" strokeDasharray="4 4" />
              <XAxis
                {...axis}
                dataKey="label"
                minTickGap={22}
                tickMargin={10}
                interval="preserveStartEnd"
                height={32}
              />
              <YAxis
                {...axis}
                width={performance ? 44 : 30}
                allowDecimals={false}
                domain={performance ? [0, 100] : [0, 'auto']}
                unit={performance ? '%' : ''}
              />
              {selection && selection[0] !== selection[1] && data[selection[0]] && data[selection[1]] && (
                <ReferenceArea
                  pointerEvents="none"
                  x1={data[selection[0]].label}
                  x2={data[selection[1]].label}
                  fill="#FFD966"
                  fillOpacity={0.18}
                />
              )}
              <Tooltip content={<ChartTip />} cursor={{ fill: '#ffffff08', stroke: '#697383' }} />
              {performance
                ? ['average', 'rate'].map((key, index) => (
                    <Line
                      key={key}
                      hide={hidden.includes(key)}
                      dataKey={key}
                      stroke={index ? colors.passed : '#FFD966'}
                      strokeWidth={2.5}
                      dot={{ r: 3 }}
                      connectNulls
                      isAnimationActive={false}
                    />
                  ))
                : keys.map((key) => (
                    <Bar
                      key={key}
                      hide={hidden.includes(key) && keys.some((k) => !hidden.includes(k))}
                      dataKey={key}
                      fill={colors[key]}
                      shape={({ x, y, width, height, index, fill }) => (
                        <rect
                          x={x}
                          y={Math.min(y, y + height)}
                          width={width}
                          height={Math.abs(height)}
                          fill={fill}
                          style={{ cursor: 'pointer' }}
                          data-bucket={index}
                          data-outcome={key}
                        />
                      )}
                      maxBarSize={42}
                      stackId="attempts"
                      isAnimationActive={false}
                    />
                  ))}
            </Chart>
          </ResponsiveContainer>
        ) : (
          <div className="empty">
            {updated
              ? performance
                ? 'No scored attempts'
                : 'No dated attempts'
              : 'Waiting for session data'}
          </div>
        )}
      </div>
      <small>
        {multiDay
          ? dayIndex(data[0].end) - dayIndex(data[0].start) + 1 + '-day intervals'
          : 'By session date'}
        {performance ? ' · Scored attempts only' : ' · Select a bar to review sessions'} · Drag to zoom
      </small>
    </section>
  );
}

export default function Analytics({ rows, attempts, groups, period, updated, drill, zoom, mode, setMode }) {
  const modes = [
    ['VR', '#FFD966'],
    ['AR', '#69b6ff'],
    ['Other', '#8592aa'],
  ].map(([name, color]) => ({
    name,
    color,
    count: attempts.filter((a) => (name === 'Other' ? !['AR', 'VR'].includes(a.mode) : a.mode === name))
      .length,
  }));
  const [vr, ar] = modes.map((m) => (attempts.length ? (100 * m.count) / attempts.length : 0));
  const comparisons = Object.entries(groups)
    .map(([key, items]) => ({
      key,
      name: scenarios[key] || items[0].scenarioTitle || key,
      ...metrics(items),
    }))
    .sort((a, b) => (a.rate ?? 101) - (b.rate ?? 101));
  return (
    <div className="analytics">
      <Trend rows={rows} attempts={attempts} updated={updated} period={period} drill={drill} zoom={zoom} />
      <section className="mode-chart">
        <h2>Attempts by mode</h2>
        <div
          className="ring"
          onClick={(event) => {
            if (event.target !== event.currentTarget) return;
            const bounds = event.currentTarget.getBoundingClientRect();
            const angle =
              (Math.atan2(
                event.clientX - bounds.left - bounds.width / 2,
                bounds.top + bounds.height / 2 - event.clientY,
              ) /
                (2 * Math.PI) +
                1) %
              1;
            if (angle * 100 < vr + ar) setMode(mode ? '' : angle * 100 < vr ? 'VR' : 'AR');
          }}
          style={{
            background: attempts.length
              ? `conic-gradient(#FFD966 ${vr}%, #69b6ff ${vr}% ${vr + ar}%, #8592aa ${vr + ar}%)`
              : '#303845',
          }}
        >
          <div>
            <strong>{updated ? attempts.length : '—'}</strong>
            <small>Total attempts</small>
          </div>
        </div>
        {modes.map(
          ({ name, color, count }) =>
            (name !== 'Other' || count > 0) && (
              <button
                key={name}
                disabled={!count || name === 'Other'}
                onClick={() => setMode(mode === name ? '' : name)}
              >
                <i style={{ background: color }} />
                {name}
                <span>{count} attempts</span>
                <b>{attempts.length ? Math.round((100 * count) / attempts.length) + '%' : '—'}</b>
              </button>
            ),
        )}
      </section>
      {comparisons.length > 0 && (
        <section className="scenarios">
          <div className="line">
            <h2>Pass rate by scenario</h2>
            <small>Passed / scored</small>
          </div>
          {comparisons.map(({ key, name, passed, scored, rate }) => (
            <button key={key} onClick={() => drill({ scenario: key })}>
              <span>{name}</span>
              <progress value={rate ?? 0} max="100" />
              <b>{rate == null ? '—' : rate + '%'}</b>
              <small>
                {passed} / {scored}
              </small>
            </button>
          ))}
        </section>
      )}
    </div>
  );
}
