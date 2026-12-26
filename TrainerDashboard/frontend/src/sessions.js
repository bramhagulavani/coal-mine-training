export const scenarios = {
  S01_ROOF_GAS_SMOKE: 'Roof fall, gas & smoke',
  S02_BLASTING: 'Blasting & misfire',
  AR_PPE_INSPECTION: 'PPE & hazard signs',
  LEGACY_CLIENT: 'Legacy submission',
  UNKNOWN: 'Unclassified',
};

export const statuses = { completed: 'Completed', in_progress: 'In progress', abandoned: 'Ended early' };

export function formatDuration(seconds) {
  if (seconds == null) return '—';
  const total = Math.max(0, Math.round(seconds));
  const hours = Math.floor(total / 3600);
  const minutes = Math.floor(total / 60) % 60;
  return hours ? `${hours}h ${minutes}m` : `${minutes}m ${total % 60}s`;
}

export function result(attempt) {
  if (attempt.status && attempt.status !== 'completed') return attempt.status;
  if (!(attempt.totalAnswered > 0)) return 'unscored';
  const percentage = attempt.percentage ?? (100 * attempt.score) / attempt.totalAnswered;
  const passed = attempt.passed ?? percentage >= (attempt.passMark ?? 0.7) * 100;
  return passed ? 'passed' : 'failed';
}

export function summarize(session) {
  const attempts = session.trainingSession ? session.attempts || [] : [session];
  const counts = {};
  for (const item of attempts) {
    const outcome = result(item);
    counts[outcome] = (counts[outcome] || 0) + 1;
  }
  const scored = attempts.filter((item) => ['passed', 'failed'].includes(result(item)));
  const points = scored.reduce((sum, item) => sum + Number(item.score), 0);
  const possible = scored.reduce((sum, item) => sum + Number(item.totalAnswered), 0);
  return { attempts, counts, points, possible };
}

export function metrics(attempts) {
  const completed = attempts.filter((item) => !item.status || item.status === 'completed');
  const scored = completed.filter((item) => item.totalAnswered > 0);
  const passed = scored.filter((item) => result(item) === 'passed').length;
  const sum = scored.reduce(
    (acc, item) => acc + Number(item.percentage ?? (100 * item.score) / item.totalAnswered),
    0,
  );
  return {
    completed: completed.length,
    scored: scored.length,
    passed,
    rate: scored.length ? Math.round((100 * passed) / scored.length) : null,
    average: scored.length ? Math.round(sum / scored.length) : null,
  };
}

export const outcomeLabels = {
  passed: 'Passed',
  failed: 'Failed',
  abandoned: 'Ended early',
  in_progress: 'In progress',
  unscored: 'Unscored',
};

export function dayString(date) {
  if (!date) return '';
  return [
    date.getFullYear(),
    String(date.getMonth() + 1).padStart(2, '0'),
    String(date.getDate()).padStart(2, '0'),
  ].join('-');
}
