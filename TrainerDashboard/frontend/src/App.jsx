import React, { useState, useEffect, useMemo, useCallback, useRef } from 'react';
import axios from 'axios';
import {
  ResponsiveContainer,
  ComposedChart,
  Bar,
  Line,
  XAxis,
  YAxis,
  Tooltip,
  ReferenceLine,
  PieChart,
  Pie,
  Cell,
  Legend,
  CartesianGrid,
} from 'recharts';
import {
  HardHat,
  ShieldAlert,
  ShieldCheck,
  RefreshCw,
  Search,
  Layers,
  Smartphone,
  Glasses,
  AlertTriangle,
  Clock,
  Activity,
  CheckCircle2,
  Database,
  FileDown,
  Eye,
  KeyRound,
  LogOut,
  User as UserIcon,
  ArrowLeftRight,
  ChevronLeft,
  ChevronRight,
  ZoomIn,
  ZoomOut,
  RotateCcw,
} from 'lucide-react';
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

const SCENARIO_LABELS = {
  S01_ROOF_GAS_SMOKE: 'S01 Roof / Gas / Smoke',
  S02_BLASTING: 'S02 Blasting & Misfire',
  AR_PPE_INSPECTION: 'AR PPE Inspection',
  LEGACY_CLIENT: 'Legacy Submission',
  UNKNOWN: 'Unclassified',
};

// Fallback demo data to showcase the industrial UI if backend is empty or unreachable
const DEMO_SESSIONS = [
  {
    _id: 'demo-1',
    sessionId: 'CMVR-S01-20261211-091402-A7F3',
    traineeId: 'MINER-084',
    mode: 'VR',
    scenario: 'S01_ROOF_GAS_SMOKE',
    status: 'completed',
    score: 3,
    totalAnswered: 4,
    percentage: 75,
    passMark: 0.75,
    passed: true,
    durationSeconds: 412,
    deviceModel: 'Meta Quest 3',
    timestamp: new Date(Date.now() - 1000 * 60 * 12).toISOString(),
  },
  {
    _id: 'demo-2',
    sessionId: 'CMVR-S02-20261211-081133-B2C9',
    traineeId: 'MINER-102',
    mode: 'VR',
    scenario: 'S02_BLASTING',
    status: 'completed',
    score: 7,
    totalAnswered: 10,
    percentage: 70,
    passMark: 0.75,
    passed: false,
    durationSeconds: 655,
    deviceModel: 'Meta Quest Pro',
    timestamp: new Date(Date.now() - 1000 * 60 * 35).toISOString(),
  },
  {
    _id: 'demo-3',
    sessionId: 'CMVR-AR-20261211-074510-44DE',
    traineeId: 'SAFETY-019',
    mode: 'AR',
    scenario: 'AR_PPE_INSPECTION',
    status: 'completed',
    score: 5,
    totalAnswered: 6,
    percentage: 83.3,
    passMark: 0.8,
    passed: true,
    durationSeconds: 288,
    deviceModel: 'Samsung Galaxy Tab Active 4 Pro',
    timestamp: new Date(Date.now() - 1000 * 60 * 70).toISOString(),
  },
  {
    _id: 'demo-4',
    sessionId: 'CMVR-S01-20261211-065502-91AB',
    traineeId: 'MINER-055',
    mode: 'VR',
    scenario: 'S01_ROOF_GAS_SMOKE',
    status: 'abandoned',
    score: 1,
    totalAnswered: 4,
    percentage: 25,
    passMark: 0.75,
    passed: false,
    durationSeconds: 141,
    deviceModel: 'HTC Vive Focus 3',
    timestamp: new Date(Date.now() - 1000 * 60 * 110).toISOString(),
  },
  {
    _id: 'demo-5',
    sessionId: 'CMVR-AR-20261211-060210-6F30',
    traineeId: 'ENGINEER-007',
    mode: 'AR',
    scenario: 'AR_PPE_INSPECTION',
    status: 'completed',
    score: 6,
    totalAnswered: 6,
    percentage: 100,
    passMark: 0.8,
    passed: true,
    durationSeconds: 322,
    deviceModel: 'RealWear Navigator 520',
    timestamp: new Date(Date.now() - 1000 * 60 * 160).toISOString(),
  },
  {
    _id: 'demo-6',
    sessionId: 'CMVR-S02-20261210-174928-C0D2',
    traineeId: 'MINER-133',
    mode: 'VR',
    scenario: 'S02_BLASTING',
    status: 'completed',
    score: 8,
    totalAnswered: 10,
    percentage: 80,
    passMark: 0.75,
    passed: true,
    durationSeconds: 780,
    deviceModel: 'Meta Quest 3',
    timestamp: new Date(Date.now() - 1000 * 60 * 240).toISOString(),
  },
];

function Dashboard({ user, token, onLogout }) {
  const [sessions, setSessions] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);
  const [backendConnected, setBackendConnected] = useState(false);
  const [isUsingDemo, setIsUsingDemo] = useState(false);
  const [searchQuery, setSearchQuery] = useState('');
  const [modeFilter, setModeFilter] = useState('ALL'); // ALL, VR, AR
  const [scenarioFilter, setScenarioFilter] = useState('ALL');
  const [statusFilter, setStatusFilter] = useState('ALL'); // ALL, PASS, FAIL, IN_PROGRESS
  const [autoRefresh, setAutoRefresh] = useState(false);
  const [lastUpdated, setLastUpdated] = useState(new Date());
  const [selectedSession, setSelectedSession] = useState(null);
  const [adminOpen, setAdminOpen] = useState(false);
  const [hoveredMode, setHoveredMode] = useState(null);
  const [isChartDragging, setIsChartDragging] = useState(false);
  const [chartZoom, setChartZoom] = useState(1);
  const [chartZoomInput, setChartZoomInput] = useState('100');
  const chartScrollRef = useRef(null);
  const chartDragRef = useRef({ active: false, startX: 0, scrollLeft: 0 });

  const isAdmin = user?.role === 'admin';
  const requestConfig = useMemo(() => ({ headers: authHeaders(token) }), [token]);

  // Format nice timestamps for display
  const formatTimestamp = (dateString) => {
    if (!dateString) return 'N/A';
    const date = new Date(dateString);
    if (isNaN(date.getTime())) return dateString;
    return new Intl.DateTimeFormat('en-US', {
      month: 'short',
      day: 'numeric',
      hour: '2-digit',
      minute: '2-digit',
      second: '2-digit',
      hour12: true,
    }).format(date);
  };

  // Fetch training sessions from the Express API
  const fetchSessions = useCallback(async (isSilent = false) => {
    if (!isSilent) setLoading(true);
    try {
      // Preferred: paginated session endpoint with rich telemetry.
      let rows = [];
      try {
        const response = await axios.get(`${API_BASE_URL}/api/sessions`, {
          ...requestConfig,
          params: { limit: 250 },
          timeout: 5000,
        });
        if (response.data && Array.isArray(response.data.data)) rows = response.data.data;
      } catch (primaryErr) {
        if (primaryErr.response?.status === 401) throw primaryErr;
        // Older backends only expose /api/dashboard/results.
        const legacy = await axios.get(`${API_BASE_URL}/api/dashboard/results`, {
          ...requestConfig,
          timeout: 5000,
        });
        if (legacy.data && Array.isArray(legacy.data.data)) rows = legacy.data.data;
      }

      if (rows.length > 0) {
        setSessions(rows);
        setIsUsingDemo(false);
      } else {
        // The API answered but the database has no sessions. Never invent rows
        // here: the trainer must be able to trust that every row is a real record.
        setSessions([]);
        setIsUsingDemo(false);
      }
      setBackendConnected(true);
      setError(null);
    } catch (err) {
      if (err.response?.status === 401) {
        onLogout();
        return;
      }
      console.warn('Backend unavailable, falling back to offline demo records:', err.message);
      setBackendConnected(false);
      setError(`Cannot reach backend at ${API_BASE_URL || window.location.origin}. Showing demo training telemetry.`);
      // If no data loaded yet, show demo data
      setSessions((prev) => (prev.length > 0 && !isUsingDemo ? prev : DEMO_SESSIONS));
      setIsUsingDemo(true);
    } finally {
      setLoading(false);
      setLastUpdated(new Date());
    }
  }, [isUsingDemo, requestConfig, onLogout]);

  // Initial load
  useEffect(() => {
    fetchSessions();
  }, [fetchSessions]);

  // Optional auto-refresh polling (useful during live training trials)
  useEffect(() => {
    if (!autoRefresh) return;
    const interval = setInterval(() => {
      fetchSessions(true);
    }, 5000);
    return () => clearInterval(interval);
  }, [autoRefresh, fetchSessions]);

  // Helper calculations for metrics and analytics
  const processedData = useMemo(() => {
    return sessions.map((item) => {
      const total = Number(item.totalAnswered) || 0;
      const scoreNum = Number(item.score) || 0;
      const percentage =
        item.percentage !== undefined && item.percentage !== null
          ? Number(item.percentage)
          : total > 0
            ? Math.round((scoreNum / total) * 1000) / 10
            : 0;
      const passMark =
        item.passMark !== undefined && item.passMark !== null ? Number(item.passMark) : 0.7;
      const isPass = typeof item.passed === 'boolean' ? item.passed : percentage >= passMark * 100;
      const status = item.status || 'completed';
      const scenario = item.scenario || 'UNKNOWN';
      return {
        ...item,
        percentage,
        passMarkPct: Math.round(passMark * 100),
        isPass,
        status,
        scenario,
        scenarioLabel: SCENARIO_LABELS[scenario] || item.scenarioTitle || scenario,
        durationLabel:
          item.durationSeconds !== undefined && item.durationSeconds !== null
            ? `${Math.floor(item.durationSeconds / 60)}m ${Math.round(item.durationSeconds % 60)
                .toString()
                .padStart(2, '0')}s`
            : '—',
        shortTime: new Date(item.timestamp || item.completedAt || item.startedAt).toLocaleTimeString([], {
          hour: '2-digit',
          minute: '2-digit',
        }),
      };
    });
  }, [sessions]);

  const attemptData = useMemo(() => processedData.flatMap((session) =>
    session.trainingSession ? (session.attempts || []).map((attempt) => ({
      ...attempt, traineeId: session.traineeId, isPass: attempt.passed,
      shortTime: new Date(attempt.startedAt).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }),
    })) : [session]
  ), [processedData]);

  // Aggregate KPI stats
  const stats = useMemo(() => {
    const total = processedData.length;
    if (total === 0)
      return { total: 0, totalRuns: 0, passRate: 0, avgPercentage: 0, vrCount: 0, arCount: 0, passCount: 0 };

    const completed = attemptData.filter((s) => s.status === 'completed');
    const passCount = completed.filter((s) => s.isPass).length;
    const passRate = completed.length > 0 ? Math.round((passCount / completed.length) * 100) : 0;
    const sumPercentage = completed.reduce((acc, curr) => acc + curr.percentage, 0);
    const avgPercentage = completed.length ? Math.round(sumPercentage / completed.length) : 0;
    const vrCount = attemptData.filter((s) => String(s.mode || '').toUpperCase() === 'VR').length;
    const arCount = attemptData.filter((s) => String(s.mode || '').toUpperCase() === 'AR').length;

    return {
      total,
      totalRuns: attemptData.length,
      passCount,
      passRate,
      avgPercentage,
      vrCount,
      arCount,
      completedCount: completed.length,
    };
  }, [processedData, attemptData]);

  // Every scenario code present in the current data set (for the filter dropdown).
  const scenarioOptions = useMemo(() => {
    const keys = Array.from(new Set(attemptData.map((s) => s.scenario).filter(Boolean)));
    return keys.sort();
  }, [attemptData]);

  // Filtered sessions for the trainee table
  const filteredSessions = useMemo(() => {
    return processedData.filter((item) => {
      const q = searchQuery.toLowerCase();
      const matchSearch =
        (item.sessionId || '').toLowerCase().includes(q) ||
        (item.traineeId || '').toLowerCase().includes(q) ||
        (item.deviceModel && item.deviceModel.toLowerCase().includes(q)) ||
        (item.scenarioLabel && item.scenarioLabel.toLowerCase().includes(q));

      const attempts = item.trainingSession ? item.attempts || [] : [item];
      const matchAttempt = (modeFilter === 'ALL' && scenarioFilter === 'ALL') || attempts.some((attempt) =>
        (modeFilter === 'ALL' || attempt.mode === modeFilter) &&
        (scenarioFilter === 'ALL' || attempt.scenario === scenarioFilter));

      const matchStatus =
        statusFilter === 'ALL' ||
        (statusFilter === 'PASS' && attempts.some((attempt) => attempt.status === 'completed' && attempt.passed)) ||
        (statusFilter === 'FAIL' && attempts.some((attempt) => attempt.status === 'completed' && !attempt.passed)) ||
        (statusFilter === 'IN_PROGRESS' && item.status === 'in_progress');

      return matchSearch && matchAttempt && matchStatus;
    });
  }, [processedData, searchQuery, modeFilter, scenarioFilter, statusFilter]);

  // Chart data: Chronological progression (oldest to newest for visual timeline).
  // Includes in-progress runs so a newly logged session shows up immediately.
  const timelineChartData = useMemo(() => {
    return attemptData
      .filter((attempt) => attempt.status === 'completed' || attempt.status === 'in_progress')
      .sort((a, b) => new Date(a.startedAt || a.timestamp) - new Date(b.startedAt || b.timestamp))
      .map((item, index) => ({
        index: index + 1,
        traineeId: item.traineeId,
        percentage: Number(item.percentage) || 0,
        score: item.score,
        total: item.totalAnswered,
        mode: item.mode,
        label: item.traineeId,
        isPass: item.isPass,
        isInProgress: item.status === 'in_progress',
        timestamp: item.startedAt || item.timestamp || item.completedAt,
      }));
  }, [attemptData]);

  // Mode ratio data for Pie Chart
  const modeChartData = useMemo(() => {
    return [
      { name: 'VR Training', value: stats.vrCount, color: '#38BDF8' }, // Neon Blue
      { name: 'AR Training', value: stats.arCount, color: '#FFD966' }, // Warning Yellow
    ].filter((item) => item.value > 0);
  }, [stats]);

  // Timeline chart width: give every bar + trainee ID enough horizontal room.
  const CHART_MIN_ZOOM_PCT = 20;
  const CHART_MAX_ZOOM_PCT = 200;
  const CHART_ZOOM_STEP_PCT = 10;
  const timelineMinWidth = Math.max(
    320,
    Math.round(timelineChartData.length * 52 * chartZoom)
  );
  const timelineBarSize = Math.min(72, Math.max(5, Math.round(30 * chartZoom)));

  const setZoomPercent = (rawPct) => {
    const numeric = Number(rawPct);
    if (!Number.isFinite(numeric)) return;
    const clamped = Math.min(CHART_MAX_ZOOM_PCT, Math.max(CHART_MIN_ZOOM_PCT, Math.round(numeric)));
    setChartZoom(clamped / 100);
    setChartZoomInput(String(clamped));
  };

  const zoomChart = (deltaPct) => {
    setZoomPercent(chartZoom * 100 + deltaPct);
  };

  const handleZoomInputChange = (event) => {
    const value = event.target.value.replace(/[^\d]/g, '').slice(0, 3);
    setChartZoomInput(value);
    const numeric = Number(value);
    if (value !== '' && numeric >= CHART_MIN_ZOOM_PCT && numeric <= CHART_MAX_ZOOM_PCT) {
      setChartZoom(numeric / 100);
    }
  };

  const commitZoomInput = () => {
    const numeric = Number(chartZoomInput);
    if (chartZoomInput === '' || !Number.isFinite(numeric)) {
      setChartZoomInput(String(Math.round(chartZoom * 100)));
      return;
    }
    setZoomPercent(numeric);
  };

  // Drag-to-scroll handlers so the wide chart can be explored with the mouse.
  const handleChartMouseDown = (event) => {
    if (event.button !== 0) return;
    const el = chartScrollRef.current;
    if (!el) return;
    chartDragRef.current = { active: true, startX: event.pageX, scrollLeft: el.scrollLeft };
    setIsChartDragging(true);
  };

  const handleChartMouseMove = (event) => {
    const drag = chartDragRef.current;
    const el = chartScrollRef.current;
    if (!drag.active || !el) return;
    event.preventDefault();
    el.scrollLeft = drag.scrollLeft - (event.pageX - drag.startX);
  };

  const stopChartDrag = () => {
    chartDragRef.current.active = false;
    setIsChartDragging(false);
  };

  const scrollChartBy = (direction) => {
    const el = chartScrollRef.current;
    if (!el) return;
    el.scrollBy({ left: direction * Math.max(280, el.clientWidth * 0.75), behavior: 'smooth' });
  };

  const hoveredModePct =
    hoveredMode && stats.totalRuns > 0 ? Math.round((hoveredMode.value / stats.totalRuns) * 100) : 0;

  return (
    <div className="min-h-screen bg-[#090b10] text-slate-100 flex flex-col font-sans selection:bg-[#FFD966] selection:text-black">
      {/* Top Industrial Hazard Accent Line */}
      <div className="h-2 w-full hazard-stripes border-b border-[#232b3d] shadow-[0_2px_10px_rgba(255,217,102,0.15)]" />

      {/* Main Container */}
      <div className="max-w-[1600px] w-full mx-auto px-4 sm:px-6 lg:px-15 py-10 space-y-8 flex-1">
        
        {/* ========================================================= */}
        {/* SECTION 1: HEADER */}
        {/* ========================================================= */}
        <header className="bg-[#121622] border border-[#232b3d] rounded-xl px-5 py-6 min-h-[120px] flex flex-col justify-center shadow-2xl relative overflow-hidden">
          {/* Subtle industrial background glow */}
          <div className="absolute top-0 right-0 -mt-10 -mr-10 w-64 h-64 bg-[#FFD966]/5 rounded-full blur-3xl pointer-events-none" />

          <div className="flex flex-col min-[1500px]:flex-row min-[1500px]:items-center justify-between gap-3">
            {/* Title & Brand */}
            <div className="flex items-center gap-2.5 shrink-0">
              <div className="p-2 bg-[#1a2030] border border-[#FFD966]/40 rounded-lg shadow-inner text-[#FFD966] flex items-center justify-center shrink-0">
                <HardHat className="w-8 h-8 stroke-[2.2]" />
              </div>
              <div className="min-w-0">
                <h1 className="text-lg sm:text-xl lg:text-2xl font-extrabold uppercase font-display text-slate-50 flex items-center gap-1.5 whitespace-nowrap leading-none">
                  <span>CoalMineVR</span>
                  <span className="text-slate-500 font-light">/</span>
                  <span className="text-[#FFD966] glow-yellow">Trainer Dashboard</span>
                </h1>
                <p className="text-[10px] sm:text-[11px] xl:text-xs text-slate-380 font-mono tracking-normal sm:tracking-wider mt-2.5 flex items-center gap-2 sm:whitespace-nowrap leading-none">
                  <span className="inline-block w-2 h-2 rounded-full bg-[#4ADE80] animate-pulse shrink-0" />
                  HAZARD AVOIDANCE & MINE RESCUE SKILL ASSESSMENT SYSTEM
                </p>
              </div>
            </div>

            {/* Server Connectivity, Time & Refresh Controls */}
            <div className="flex flex-wrap min-[1500px]:flex-nowrap items-center gap-1.5">
              {/* Backend Status Badge */}
              <div
                className={`flex items-center gap-1.5 px-2 h-9 rounded-md text-[10px] font-mono border whitespace-nowrap shrink-0 leading-none ${
                  backendConnected
                    ? 'bg-[#4ADE80]/10 border-[#4ADE80]/40 text-[#4ADE80]'
                    : 'bg-[#FFD966]/10 border-[#FFD966]/40 text-[#FFD966]'
                }`}
              >
                <Database className="w-4 h-4 shrink-0" />
                <span>
                  {backendConnected
                    ? API_BASE_URL
                      ? `API CONNECTED · ${API_BASE_URL.replace(/^https?:\/\//, '')}`
                      : 'API CONNECTED'
                    : 'OFFLINE / DEMO TELEMETRY'}
                </span>
              </div>

              {/* Auto Refresh Toggle */}
              <button
                type="button"
                onClick={() => setAutoRefresh(!autoRefresh)}
                className={`flex items-center gap-1.5 px-2.5 h-9 rounded-md text-[11px] font-mono font-medium border whitespace-nowrap shrink-0 transition-colors ${
                  autoRefresh
                    ? 'bg-[#38BDF8]/20 border-[#38BDF8] text-[#38BDF8]'
                    : 'bg-[#181d2a] border-[#2b3548] text-slate-400 hover:text-slate-200'
                }`}
                title="Toggle automatic polling every 5s"
              >
                <Activity className={`w-4 h-4 shrink-0 ${autoRefresh ? 'animate-spin' : ''}`} />
                <span>LIVE SYNC: {autoRefresh ? 'ON (5s)' : 'OFF'}</span>
              </button>

              {/* Manual Refresh Button */}
              <button
                type="button"
                onClick={() => fetchSessions()}
                disabled={loading}
                className="flex items-center gap-1.5 px-2.5 h-9 rounded-md text-[11px] font-mono font-semibold bg-[#FFD966] hover:bg-[#ffe38a] text-black whitespace-nowrap shrink-0 transition-all shadow-md active:scale-95 disabled:opacity-50"
              >
                <RefreshCw className={`w-4 h-4 shrink-0 ${loading ? 'animate-spin' : ''}`} />
                <span>REFRESH</span>
              </button>

              {/* Admin Access Token Console */}
              {isAdmin && (
                <button
                  type="button"
                  onClick={() => setAdminOpen(true)}
                  className="flex items-center gap-1.5 px-2.5 h-9 rounded-md text-[11px] font-mono font-semibold bg-[#181d2a] border border-[#FFD966]/50 text-[#FFD966] hover:bg-[#FFD966]/10 hover:border-[#FFD966] whitespace-nowrap shrink-0 transition-all shadow-md active:scale-95"
                  title="Generate access tokens and manage users"
                >
                  <KeyRound className="w-4 h-4 shrink-0" />
                  <span>ACCESS TOKENS</span>
                </button>
              )}

              {/* Signed-in User + Logout */}
              <div className="flex items-center gap-2 pl-2 border-l border-[#232b3d] shrink-0">
                <div className="flex items-center gap-2 min-w-0" title={user?.name || user?.email}>
                  <span className="w-8 h-8 rounded-md bg-[#1a2233] border border-[#31405c] shadow-inner flex items-center justify-center text-[#FFD966] shrink-0">
                    <UserIcon className="w-4 h-4" />
                  </span>
                  <div className="min-w-0 hidden sm:flex flex-col justify-center">
                    <div className="text-[11px] font-mono font-semibold text-slate-100 truncate max-w-[130px] leading-[14px]">
                      {user?.name || user?.email}
                    </div>
                    <div className="text-[9px] font-mono uppercase tracking-wider flex items-center gap-1 leading-[12px] mt-0.5">
                      <span
                        className={`inline-block w-1.5 h-1.5 rounded-full ${
                          isAdmin
                            ? 'bg-[#FFD966] shadow-[0_0_6px_rgba(255,217,102,0.8)]'
                            : 'bg-[#38BDF8] shadow-[0_0_6px_rgba(56,189,248,0.8)]'
                        }`}
                      />
                      <span className={isAdmin ? 'text-[#FFD966]' : 'text-[#38BDF8]'}>
                        {isAdmin ? 'ADMIN' : 'TRAINER'}
                      </span>
                    </div>
                  </div>
                </div>
                <button
                  type="button"
                  onClick={onLogout}
                  className="flex items-center gap-1.5 px-2.5 h-9 rounded-md text-[11px] font-mono font-semibold bg-[#181d2a] border border-[#2b3548] text-slate-300 hover:text-[#F87171] hover:border-red-700/60 hover:bg-red-950/20 whitespace-nowrap shrink-0 transition-colors"
                  title="Sign out of the dashboard"
                >
                  <LogOut className="w-4 h-4 shrink-0" />
                  <span>LOGOUT</span>
                </button>
              </div>
            </div>
          </div>

          {/* Offline/Warning Alert Banner if backend is disconnected */}
          {error && (
            <div className="mt-4 p-3 bg-amber-950/40 border border-amber-600/40 rounded-lg flex items-center justify-between text-xs text-amber-300 font-mono">
              <div className="flex items-center gap-2">
                <AlertTriangle className="w-4 h-4 text-[#FFD966] shrink-0" />
                <span>{error}</span>
              </div>
              <span className="text-slate-400 text-[11px] hidden sm:inline">Start server with: `node server.js`</span>
            </div>
          )}
        </header>

        {/* ========================================================= */}
        {/* KPI OVERVIEW CARDS */}
        {/* ========================================================= */}
        <div className="grid grid-cols-2 md:grid-cols-4 gap-4">
          {/* Card 1: Total Sessions */}
          <div className="bg-[#121622] border border-[#232b3d] p-4 rounded-xl shadow-lg relative overflow-hidden group hover:border-[#FFD966]/50 hover:-translate-y-0.5 hover:shadow-[0_10px_28px_rgba(255,217,102,0.08)] transition-all duration-200">
            <div className="flex items-center justify-between text-slate-400 mb-1">
              <span className="text-xs uppercase font-mono tracking-wider">Total Sessions</span>
              <Layers className="w-4 h-4 text-slate-400 group-hover:text-[#FFD966] transition-colors" />
            </div>
            <div className="text-2xl sm:text-3xl font-extrabold font-mono text-slate-100">{stats.total}</div>
            <div className="text-[11px] text-slate-400 font-mono mt-1">Logged mine evaluations</div>
          </div>

          {/* Card 2: Average Score */}
          <div className="bg-[#121622] border border-[#232b3d] p-4 rounded-xl shadow-lg relative overflow-hidden group hover:border-[#FFD966]/50 hover:-translate-y-0.5 hover:shadow-[0_10px_28px_rgba(255,217,102,0.08)] transition-all duration-200">
            <div className="flex items-center justify-between text-slate-400 mb-1">
              <span className="text-xs uppercase font-mono tracking-wider">Average Score</span>
              <Activity className="w-4 h-4 text-[#FFD966]" />
            </div>
            <div className="text-2xl sm:text-3xl font-extrabold font-mono text-[#FFD966]">
              {stats.avgPercentage}%
            </div>
            <div className="text-[11px] text-slate-400 font-mono mt-1">Scenario pass marks: 75% / 80%</div>
          </div>

          {/* Card 3: Safety Compliance / Pass Rate */}
          <div className="bg-[#121622] border border-[#232b3d] p-4 rounded-xl shadow-lg relative overflow-hidden group hover:border-[#FFD966]/50 hover:-translate-y-0.5 hover:shadow-[0_10px_28px_rgba(255,217,102,0.08)] transition-all duration-200">
            <div className="flex items-center justify-between text-slate-400 mb-1">
              <span className="text-xs uppercase font-mono tracking-wider">Pass Rate</span>
              <ShieldCheck className="w-4 h-4 text-[#4ADE80]" />
            </div>
            <div className="text-2xl sm:text-3xl font-extrabold font-mono text-[#4ADE80] glow-green">
              {stats.passRate}%
            </div>
            <div className="text-[11px] text-slate-400 font-mono mt-1">
              {stats.passCount} of {stats.completedCount || 0} completed runs passed
            </div>
          </div>

          {/* Card 4: Hardware / Mode Split */}
          <div className="bg-[#121622] border border-[#232b3d] p-4 rounded-xl shadow-lg relative overflow-hidden group hover:border-[#FFD966]/50 hover:-translate-y-0.5 hover:shadow-[0_10px_28px_rgba(255,217,102,0.08)] transition-all duration-200">
            <div className="flex items-center justify-between text-slate-400 mb-1">
              <span className="text-xs uppercase font-mono tracking-wider">Hardware Split</span>
              <Glasses className="w-4 h-4 text-cyan-400" />
            </div>
            <div className="text-xl sm:text-2xl font-extrabold font-mono text-slate-100 flex items-center gap-3">
              <span className="text-cyan-400">VR: {stats.vrCount}</span>
              <span className="text-slate-600">|</span>
              <span className="text-[#FFD966]">AR: {stats.arCount}</span>
            </div>
            <div className="text-[11px] text-slate-400 font-mono mt-1">Headset vs tablet drill runs</div>
          </div>
        </div>

        {/* ========================================================= */}
        {/* SECTION 2: ANALYTICS OVERVIEW (TOP) */}
        {/* ========================================================= */}
        <div className="grid grid-cols-1 lg:grid-cols-3 gap-6">
          {/* Main Bar/Area Chart: Scores Over Time */}
          <div className="lg:col-span-2 bg-[#121622] border border-[#232b3d] rounded-xl p-5 shadow-2xl flex flex-col justify-between">
            <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-2 mb-4 pb-3 border-b border-[#232b3d]">
              <div>
                <h2 className="text-lg font-bold font-mono text-slate-100 flex items-center gap-2">
                  <Activity className="w-4 h-4 text-[#FFD966]" />
                  <span>TRAINEE SCORE PERFORMANCE</span>
                </h2>
                <p className="text-xs text-slate-400 font-mono">
                  Scores by completed scenario attempt
                </p>
              </div>

              {/* Legend Badges */}
              <div className="flex items-center gap-3 text-xs font-mono">
                <span className="flex items-center gap-1.5 text-slate-300">
                  <span className="w-2.5 h-2.5 rounded-sm bg-[#4ADE80]" />
                  Pass
                </span>
                <span className="flex items-center gap-1.5 text-slate-300">
                  <span className="w-2.5 h-2.5 rounded-sm bg-[#F87171]" />
                  Failed
                </span>
                <span className="flex items-center gap-1.5 text-slate-300">
                  <span className="w-2.5 h-2.5 rounded-sm bg-[#38BDF8]" />
                  In Progress
                </span>
              </div>
            </div>

            {/* Chart scroll & zoom helpers */}
            <div className="flex flex-wrap items-center justify-between gap-2 mb-1">
              <span className="text-[10px] font-mono text-slate-500 flex items-center gap-1.5">
                <ArrowLeftRight className="w-3.5 h-3.5 text-slate-500" />
                Scroll or drag the chart to explore all trainees
              </span>
              <div className="flex items-center gap-1">
                <button
                  type="button"
                  onClick={() => scrollChartBy(-1)}
                  className="w-7 h-7 rounded border border-[#2b3548] bg-[#181d2a] text-slate-300 hover:text-[#FFD966] hover:border-[#FFD966]/60 flex items-center justify-center transition-colors"
                  title="Scroll chart left"
                  aria-label="Scroll chart left"
                >
                  <ChevronLeft className="w-4 h-4" />
                </button>
                <button
                  type="button"
                  onClick={() => scrollChartBy(1)}
                  className="w-7 h-7 rounded border border-[#2b3548] bg-[#181d2a] text-slate-300 hover:text-[#FFD966] hover:border-[#FFD966]/60 flex items-center justify-center transition-colors"
                  title="Scroll chart right"
                  aria-label="Scroll chart right"
                >
                  <ChevronRight className="w-4 h-4" />
                </button>

                <span className="w-px h-5 bg-[#2b3548] mx-1" />

                <button
                  type="button"
                  onClick={() => zoomChart(-CHART_ZOOM_STEP_PCT)}
                  disabled={chartZoom * 100 <= CHART_MIN_ZOOM_PCT}
                  className="w-7 h-7 rounded border border-[#2b3548] bg-[#181d2a] text-slate-300 hover:text-[#38BDF8] hover:border-[#38BDF8]/60 disabled:opacity-40 disabled:cursor-not-allowed flex items-center justify-center transition-colors"
                  title="Zoom out chart (min 20%)"
                  aria-label="Zoom out chart"
                >
                  <ZoomOut className="w-4 h-4" />
                </button>
                <div
                  className="flex items-center h-7 rounded border border-[#2b3548] bg-[#181d2a] focus-within:border-[#38BDF8] transition-colors"
                  title="Enter chart zoom percentage (20–200%)"
                >
                  <input
                    type="text"
                    inputMode="numeric"
                    value={chartZoomInput}
                    onChange={handleZoomInputChange}
                    onBlur={commitZoomInput}
                    onKeyDown={(event) => {
                      if (event.key === 'Enter') event.currentTarget.blur();
                    }}
                    aria-label="Chart zoom percentage"
                    className="w-10 h-full bg-transparent text-center text-[10px] font-mono text-slate-100 focus:outline-none"
                  />
                  <span className="pr-1.5 text-[10px] font-mono text-slate-400">%</span>
                </div>
                <button
                  type="button"
                  onClick={() => zoomChart(CHART_ZOOM_STEP_PCT)}
                  disabled={chartZoom * 100 >= CHART_MAX_ZOOM_PCT}
                  className="w-7 h-7 rounded border border-[#2b3548] bg-[#181d2a] text-slate-300 hover:text-[#38BDF8] hover:border-[#38BDF8]/60 disabled:opacity-40 disabled:cursor-not-allowed flex items-center justify-center transition-colors"
                  title="Zoom in chart (max 200%)"
                  aria-label="Zoom in chart"
                >
                  <ZoomIn className="w-4 h-4" />
                </button>
                <button
                  type="button"
                  onClick={() => setZoomPercent(100)}
                  disabled={Math.round(chartZoom * 100) === 100}
                  className="w-7 h-7 rounded border border-[#2b3548] bg-[#181d2a] text-slate-300 hover:text-[#FFD966] hover:border-[#FFD966]/60 disabled:opacity-40 disabled:cursor-not-allowed flex items-center justify-center transition-colors"
                  title="Reset zoom (100%)"
                  aria-label="Reset chart zoom"
                >
                  <RotateCcw className="w-3.5 h-3.5" />
                </button>
              </div>
            </div>

            {/* Recharts Performance Chart (horizontally scrollable / draggable) */}
            <div
              ref={chartScrollRef}
              onMouseDown={handleChartMouseDown}
              onMouseMove={handleChartMouseMove}
              onMouseUp={stopChartDrag}
              onMouseLeave={stopChartDrag}
              className={`w-full overflow-x-auto overflow-y-hidden pb-2 select-none ${
                isChartDragging ? 'cursor-grabbing' : 'cursor-grab'
              }`}
            >
              <div style={{ width: `${timelineMinWidth}px`, minWidth: '100%' }} className="h-72 sm:h-80">
              <ResponsiveContainer width="100%" height="100%">
                <ComposedChart data={timelineChartData} margin={{ top: 10, right: 16, left: -12, bottom: 0 }}>
                  <CartesianGrid strokeDasharray="3 3" stroke="#1f2736" vertical={false} />
                  <XAxis
                    dataKey="label"
                    height={62}
                    stroke="#64748b"
                    tick={{ fill: '#94a3b8', fontSize: 10, fontFamily: 'monospace' }}
                    angle={-35}
                    textAnchor="end"
                    interval={0}
                    tickMargin={8}
                  />
                  <YAxis
                    domain={[0, 100]}
                    stroke="#64748b"
                    tick={{ fill: '#94a3b8', fontSize: 11, fontFamily: 'monospace' }}
                    tickFormatter={(val) => `${val}%`}
                  />
                  <Tooltip
                    cursor={{ fill: 'rgba(255,217,102,0.06)', stroke: 'rgba(255,217,102,0.25)' }}
                    content={({ active, payload }) => {
                      if (!active || !payload || !payload.length) return null;
                      const data = payload[0].payload;
                      return (
                        <div className="bg-[#0b0e14] border border-[#3b475e] p-3 rounded-md shadow-xl font-mono text-xs space-y-1">
                          <div className="font-bold text-[#FFD966] flex items-center justify-between gap-4">
                            <span>{data.traineeId}</span>
                            <span className="px-1.5 py-0.5 rounded text-[10px] bg-slate-800 text-slate-300">
                              {data.mode}
                            </span>
                          </div>
                          <div className="text-slate-400">
                            Time: <span className="text-slate-200">{formatTimestamp(data.timestamp)}</span>
                          </div>
                          <div className="text-slate-300">
                            Score: <span className="font-bold text-white">{data.score} / {data.total}</span> ({data.percentage}%)
                          </div>
                          <div
                            className={
                              data.isInProgress
                                ? 'text-[#38BDF8] font-semibold'
                                : data.isPass
                                  ? 'text-[#4ADE80] font-semibold'
                                  : 'text-[#F87171] font-semibold'
                            }
                          >
                            {data.isInProgress
                              ? 'Status: ◌ IN PROGRESS'
                              : `Status: ${data.isPass ? '✓ PASSED SAFETY' : '⚠ NEEDS RETRAINING'}`}
                          </div>
                        </div>
                      );
                    }}
                  />
                  {/* Passing Threshold 70% Reference Line */}
                  <ReferenceLine
                    y={75}
                    stroke="#FFD966"
                    strokeDasharray="4 4"
                    strokeWidth={1.5}
                    label={{
                      value: 'SCENARIO PASS BAND (75-80%)',
                      position: 'insideTopRight',
                      fill: '#FFD966',
                      fontSize: 10,
                      fontFamily: 'monospace',
                    }}
                  />
                  <Bar dataKey="percentage" radius={[4, 4, 0, 0]} maxBarSize={timelineBarSize} activeBar={{ fillOpacity: 1 }}>
                    {timelineChartData.map((entry, index) => (
                      <Cell
                        key={`cell-${index}`}
                        fill={entry.isInProgress ? '#38BDF8' : entry.isPass ? '#4ADE80' : '#F87171'}
                        fillOpacity={0.85}
                      />
                    ))}
                  </Bar>
                  <Line
                    type="monotone"
                    dataKey="percentage"
                    stroke="#FFD966"
                    strokeWidth={2}
                    dot={{ fill: '#FFD966', r: 3 }}
                    activeDot={{ r: 5, fill: '#FFD966', stroke: '#090b10', strokeWidth: 2 }}
                  />
                </ComposedChart>
              </ResponsiveContainer>
              </div>
            </div>
          </div>

          {/* Secondary Chart: VR vs AR Training Ratio Pie/Donut */}
          <div className="bg-[#121622] border border-[#232b3d] rounded-xl p-5 shadow-2xl flex flex-col justify-between">
            <div className="mb-2 pb-3 border-b border-[#232b3d]">
              <h2 className="text-lg font-bold font-mono text-slate-100 flex items-center gap-2">
                <Glasses className="w-4 h-4 text-cyan-400" />
                <span>AR VS VR DEPLOYMENT RATIO</span>
              </h2>
              <p className="text-xs text-slate-400 font-mono">
                Distribution of immersive headset vs mobile AR drill runs
              </p>
            </div>

            <div className="h-56 sm:h-64 w-full relative flex items-center justify-center">
              <ResponsiveContainer width="100%" height="100%">
                <PieChart>
                  <Pie
                    data={modeChartData}
                    cx="50%"
                    cy="50%"
                    innerRadius={55}
                    outerRadius={80}
                    paddingAngle={6}
                    dataKey="value"
                    onMouseEnter={(_, index) => setHoveredMode(modeChartData[index] || null)}
                    onMouseLeave={() => setHoveredMode(null)}
                  >
                    {modeChartData.map((entry, index) => (
                      <Cell key={`slice-${index}`} fill={entry.color} stroke="#121622" strokeWidth={2} />
                    ))}
                  </Pie>
                  <Tooltip
                    content={({ active, payload }) => {
                      if (!active || !payload || !payload.length) return null;
                      const d = payload[0];
                      return (
                        <div className="bg-[#0b0e14] border border-[#3b475e] p-2 rounded shadow font-mono text-xs">
                          <span style={{ color: d.payload.color }}>{d.name}: </span>
                          <span className="font-bold text-white">{d.value} runs</span>
                        </div>
                      );
                    }}
                  />
                  <Legend
                    verticalAlign="bottom"
                    iconType="circle"
                    formatter={(val) => <span className="text-xs font-mono text-slate-300">{val}</span>}
                  />
                </PieChart>
              </ResponsiveContainer>

              {/* Total count / hovered slice badge inside donut */}
              <div className="absolute inset-0 flex flex-col items-center justify-center pointer-events-none pb-6">
                {hoveredMode ? (
                  <>
                    <span className="text-2xl font-black font-mono" style={{ color: hoveredMode.color }}>
                      {hoveredMode.value}
                    </span>
                    <span className="text-[10px] font-mono text-slate-200 uppercase tracking-wider text-center leading-tight">
                      {hoveredMode.name}
                    </span>
                    <span className="text-[10px] font-mono text-slate-400">{hoveredModePct}% of runs</span>
                  </>
                ) : (
                  <>
                    <span className="text-2xl font-black font-mono text-slate-100">{stats.totalRuns}</span>
                    <span className="text-[10px] font-mono text-slate-400 uppercase">Total Runs</span>
                  </>
                )}
              </div>
            </div>

            {/* Quick breakdown footer (hover to inspect, click to filter log) */}
            <div className="grid grid-cols-2 gap-2 pt-2 border-t border-[#232b3d] text-center font-mono text-xs">
              <button
                type="button"
                onMouseEnter={() =>
                  setHoveredMode({ name: 'VR Training', value: stats.vrCount, color: '#38BDF8' })
                }
                onMouseLeave={() => setHoveredMode(null)}
                onClick={() => setModeFilter((prev) => (prev === 'VR' ? 'ALL' : 'VR'))}
                title="Hover to inspect VR share — click to filter the log by VR"
                className={`bg-[#181d2a] p-2 rounded border transition-all cursor-pointer ${
                  modeFilter === 'VR'
                    ? 'border-[#38BDF8] ring-1 ring-[#38BDF8]/40'
                    : 'border-[#2b3548] hover:border-[#38BDF8]/70'
                }`}
              >
                <div className="text-cyan-400 font-bold">VR IMMERSIVE</div>
                <div className="text-slate-300">
                  {stats.vrCount} ({stats.totalRuns > 0 ? Math.round((stats.vrCount / stats.totalRuns) * 100) : 0}%)
                </div>
              </button>
              <button
                type="button"
                onMouseEnter={() =>
                  setHoveredMode({ name: 'AR Training', value: stats.arCount, color: '#FFD966' })
                }
                onMouseLeave={() => setHoveredMode(null)}
                onClick={() => setModeFilter((prev) => (prev === 'AR' ? 'ALL' : 'AR'))}
                title="Hover to inspect AR share — click to filter the log by AR"
                className={`bg-[#181d2a] p-2 rounded border transition-all cursor-pointer ${
                  modeFilter === 'AR'
                    ? 'border-[#FFD966] ring-1 ring-[#FFD966]/40'
                    : 'border-[#2b3548] hover:border-[#FFD966]/70'
                }`}
              >
                <div className="text-[#FFD966] font-bold">AR FIELD TEST</div>
                <div className="text-slate-300">
                  {stats.arCount} ({stats.totalRuns > 0 ? Math.round((stats.arCount / stats.totalRuns) * 100) : 0}%)
                </div>
              </button>
            </div>
          </div>
        </div>

        {/* ========================================================= */}
        {/* SECTION 3: TRAINEE RESULTS TABLE (BOTTOM) */}
        {/* ========================================================= */}
        <div className="bg-[#121622] border border-[#232b3d] rounded-xl shadow-2xl overflow-hidden">
          {/* Table Controls Header */}
          <div className="p-4 sm:p-5 border-b border-[#232b3d] flex flex-col md:flex-row md:items-center justify-between gap-4">
            <div>
              <h2 className="text-lg font-bold font-mono text-slate-100 flex items-center gap-2">
                <ShieldAlert className="w-5 h-5 text-[#FFD966]" />
                <span>TRAINEE SAFETY ASSESSMENT LOG</span>
              </h2>
              <p className="text-xs text-slate-400 font-mono mt-0.5">
                Detailed record of trainee responses, devices, and safety pass/fail compliance.
              </p>
            </div>

            {/* Filter and Search Bar */}
            <div className="flex flex-wrap items-center gap-3">
              {/* Search Box */}
              <div className="relative">
                <Search className="w-4 h-4 text-slate-400 absolute left-3 top-1/2 -translate-y-1/2" />
                <input
                  type="text"
                  placeholder="Search Trainee or Device..."
                  value={searchQuery}
                  onChange={(e) => setSearchQuery(e.target.value)}
                  className="bg-[#181d2a] border border-[#2b3548] rounded-md pl-9 pr-3 py-1.5 text-xs font-mono text-slate-200 placeholder-slate-500 focus:outline-none focus:border-[#FFD966] w-48 sm:w-60 transition-colors"
                />
              </div>

              {/* Mode Filter Dropdown */}
              <div className="flex items-center space-x-1 bg-[#181d2a] border border-[#2b3548] rounded-md p-0.5 text-xs font-mono">
                {['ALL', 'VR', 'AR'].map((mode) => (
                  <button
                    key={mode}
                    onClick={() => setModeFilter(mode)}
                    className={`px-2.5 py-1 rounded text-xs transition-colors ${
                      modeFilter === mode
                        ? 'bg-[#FFD966] text-black font-bold'
                        : 'text-slate-400 hover:text-slate-200'
                    }`}
                  >
                    {mode}
                  </button>
                ))}
              </div>

              {/* Scenario Filter Dropdown */}
              <select
                value={scenarioFilter}
                onChange={(e) => setScenarioFilter(e.target.value)}
                className="bg-[#181d2a] border border-[#2b3548] rounded-md px-2.5 py-1.5 text-xs font-mono text-slate-200 focus:outline-none focus:border-[#FFD966] transition-colors max-w-[190px]"
                title="Filter by training scenario"
              >
                <option value="ALL">All Scenarios</option>
                {scenarioOptions.map((code) => (
                  <option key={code} value={code}>
                    {SCENARIO_LABELS[code] || code}
                  </option>
                ))}
              </select>

              {/* Status Filter */}
              <div className="flex items-center space-x-1 bg-[#181d2a] border border-[#2b3548] rounded-md p-0.5 text-xs font-mono">
                {[
                  { key: 'ALL', label: 'All Status' },
                  { key: 'PASS', label: 'Passed' },
                  { key: 'FAIL', label: 'Failed' },
                  { key: 'IN_PROGRESS', label: 'Live' },
                ].map((s) => (
                  <button
                    key={s.key}
                    onClick={() => setStatusFilter(s.key)}
                    className={`px-2.5 py-1 rounded text-xs transition-colors ${
                      statusFilter === s.key
                        ? s.key === 'FAIL'
                          ? 'bg-[#F87171] text-black font-bold'
                          : s.key === 'IN_PROGRESS'
                            ? 'bg-[#38BDF8] text-black font-bold'
                            : 'bg-[#4ADE80] text-black font-bold'
                        : 'text-slate-400 hover:text-slate-200'
                    }`}
                  >
                    {s.label}
                  </button>
                ))}
              </div>
            </div>
          </div>

          {/* Results Table */}
          <div className="overflow-x-auto">
            <table className="w-full text-left border-collapse font-mono text-xs">
              <thead>
                <tr className="bg-[#0e111a] text-slate-400 uppercase tracking-wider border-b border-[#232b3d]">
                  <th className="py-3 px-4 font-semibold">Session ID</th>
                  <th className="py-3 px-4 font-semibold">Trainee</th>
                  <th className="py-3 px-4 font-semibold">Scenario</th>
                  <th className="py-3 px-4 font-semibold">Mode</th>
                  <th className="py-3 px-4 font-semibold">Score</th>
                  <th className="py-3 px-4 font-semibold">Status</th>
                  <th className="py-3 px-4 font-semibold">Duration</th>
                  <th className="py-3 px-4 font-semibold">Timestamp</th>
                  <th className="py-3 px-4 font-semibold text-right">Report</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[#1e2535]">
                {filteredSessions.length > 0 ? (
                  filteredSessions.map((session) => {
                    const isBelowThreshold = !session.trainingSession && !session.isPass;
                    const isLive = session.status === 'in_progress';
                    const isAbandoned = session.status === 'abandoned';
                    const rowKey = session.sessionId || session._id;

                    return (
                      <tr
                        key={rowKey}
                        onClick={() => setSelectedSession(session)}
                        className={`cursor-pointer transition-colors ${
                          isLive
                            ? 'bg-cyan-950/20 hover:bg-cyan-900/30 border-l-4 border-l-[#38BDF8]'
                            : isBelowThreshold
                              ? 'bg-red-950/25 hover:bg-red-900/40 border-l-4 border-l-[#F87171]'
                              : 'hover:bg-[#181d2a]/70 border-l-4 border-l-transparent'
                        }`}
                        title="Open full session detail"
                      >
                        {/* Session ID */}
                        <td className="py-3.5 px-4">
                          <span
                            className="inline-block max-w-[190px] truncate font-mono text-[11px] text-[#38BDF8]"
                            title={rowKey}
                          >
                            {rowKey}
                          </span>
                          <div className="text-[10px] text-slate-500 truncate max-w-[190px]">
                            {session.deviceModel || 'Unknown Hardware'}
                          </div>
                        </td>

                        {/* Trainee ID */}
                        <td className="py-3.5 px-4 font-bold text-slate-100">
                          <div className="flex items-center gap-2">
                            <span className="w-7 h-7 rounded bg-[#1e2538] flex items-center justify-center text-slate-300 font-mono text-xs border border-[#2d3852]">
                              {(session.traineeId || 'NA').slice(0, 2).toUpperCase()}
                            </span>
                            <span className={isBelowThreshold && !isLive ? 'text-red-200' : 'text-slate-100'}>
                              {session.traineeId || 'UNKNOWN'}
                            </span>
                          </div>
                        </td>

                        {/* Scenario */}
                        <td className="py-3.5 px-4 text-slate-300">
                          <span className="inline-block max-w-[180px] truncate" title={session.scenarioLabel}>
                            {session.trainingSession ? `${session.attempts?.length || 0} runs` : session.scenarioLabel}
                          </span>
                        </td>

                        {/* Mode Badge */}
                        <td className="py-3.5 px-4">
                          <span
                            className={`inline-flex items-center gap-1 px-2.5 py-0.5 rounded text-[11px] font-bold border ${
                              session.mode === 'VR'
                                ? 'bg-cyan-950/60 text-cyan-300 border-cyan-700/50'
                                : 'bg-amber-950/60 text-[#FFD966] border-amber-600/50'
                            }`}
                          >
                            {session.mode === 'VR' ? (
                              <Glasses className="w-3 h-3" />
                            ) : (
                              <Smartphone className="w-3 h-3" />
                            )}
                            {session.mode}
                          </span>
                        </td>

                        {/* Score + percentage */}
                        <td className="py-3.5 px-4">
                          <div className="text-slate-300">
                            <span className="font-semibold text-white">{session.score}</span>
                            <span className="text-slate-500 font-normal"> / {session.totalAnswered}</span>
                          </div>
                          <div className="flex items-center gap-2 mt-1">
                            <span
                              className={`font-bold text-[11px] ${
                                isLive ? 'text-[#38BDF8]' : isBelowThreshold ? 'text-[#F87171]' : 'text-[#4ADE80]'
                              }`}
                            >
                              {session.percentage}%
                            </span>
                            <div className="w-14 h-1.5 bg-[#181e2b] rounded-full overflow-hidden border border-[#263147]">
                              <div
                                className={`h-full rounded-full ${
                                  isLive ? 'bg-[#38BDF8]' : isBelowThreshold ? 'bg-[#F87171]' : 'bg-[#4ADE80]'
                                }`}
                                style={{ width: `${Math.min(100, Math.max(0, session.percentage))}%` }}
                              />
                            </div>
                          </div>
                        </td>

                        {/* Status */}
                        <td className="py-3.5 px-4">
                          {isLive ? (
                            <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded text-[10px] font-bold bg-cyan-950/50 text-[#38BDF8] border border-cyan-700/60">
                              <span className="w-1.5 h-1.5 rounded-full bg-[#38BDF8] animate-pulse" />
                              IN PROGRESS
                            </span>
                          ) : isAbandoned ? (
                            <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded text-[10px] font-bold bg-slate-800/70 text-slate-300 border border-slate-600/60">
                              <AlertTriangle className="w-3 h-3" />
                              ABANDONED
                            </span>
                          ) : session.trainingSession ? (
                            <span className="text-emerald-300">COMPLETED</span>
                          ) : isBelowThreshold ? (
                            <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded text-[10px] font-bold bg-red-900/50 text-[#F87171] border border-red-700/60">
                              <AlertTriangle className="w-3 h-3" />
                              FAILED
                            </span>
                          ) : (
                            <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded text-[10px] font-bold bg-emerald-950/60 text-[#4ADE80] border border-emerald-700/50">
                              <CheckCircle2 className="w-3 h-3" />
                              PASSED
                            </span>
                          )}
                          <div className="text-[10px] text-slate-500 mt-1 font-mono">
                            {session.trainingSession ? "Completed runs" : `pass ≥ ${session.passMarkPct}%`}
                          </div>
                        </td>

                        {/* Duration */}
                        <td className="py-3.5 px-4 text-slate-300 whitespace-nowrap font-mono text-[11px]">
                          {session.durationLabel}
                        </td>

                        {/* Timestamp */}
                        <td className="py-3.5 px-4 text-slate-400 text-[11px] whitespace-nowrap">
                          <div className="flex items-center gap-1.5">
                            <Clock className="w-3 h-3 text-slate-500" />
                            <span>{formatTimestamp(session.timestamp || session.startedAt)}</span>
                          </div>
                        </td>

                        {/* Report actions */}
                        <td className="py-3.5 px-4 text-right">
                          <div className="inline-flex items-center gap-1">
                            <button
                              type="button"
                              onClick={(e) => {
                                e.stopPropagation();
                                setSelectedSession(session);
                              }}
                              className="p-1.5 rounded border border-[#2b3548] bg-[#181d2a] text-slate-300 hover:text-[#38BDF8] hover:border-[#38BDF8]/60 transition-colors"
                              title="View details"
                            >
                              <Eye className="w-3.5 h-3.5" />
                            </button>
                            <a
                              href={`${API_BASE_URL}/api/sessions/${encodeURIComponent(rowKey)}/report.pdf?token=${encodeURIComponent(token)}`}
                              target="_blank"
                              rel="noreferrer"
                              onClick={(e) => e.stopPropagation()}
                              className="p-1.5 rounded border border-[#2b3548] bg-[#181d2a] text-slate-300 hover:text-[#FFD966] hover:border-[#FFD966]/60 transition-colors"
                              title="Download PDF report"
                            >
                              <FileDown className="w-3.5 h-3.5" />
                            </a>
                          </div>
                        </td>
                      </tr>
                    );
                  })
                ) : (
                  <tr>
                    <td colSpan={9} className="py-12 text-center text-slate-400">
                      <div className="flex flex-col items-center justify-center space-y-2">
                        <AlertTriangle className="w-8 h-8 text-[#FFD966]" />
                        <p className="text-sm font-semibold text-slate-200">
                          {sessions.length === 0
                            ? 'No training sessions recorded yet'
                            : 'No training sessions matched filters'}
                        </p>
                        <p className="text-xs text-slate-500">
                          {sessions.length === 0
                            ? 'Sessions appear here as soon as a trainee completes a drill in the VR/AR app.'
                            : 'Try adjusting the search query or reset the mode/scenario/status filters.'}
                        </p>
                      </div>
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>

          {/* Table Footer */}
          <div className="p-3 bg-[#0e111a] border-t border-[#232b3d] flex flex-col sm:flex-row sm:items-center justify-between text-xs font-mono text-slate-400 gap-2">
            <div>
              Showing <span className="font-bold text-slate-200">{filteredSessions.length}</span> of{' '}
              <span className="font-bold text-slate-200">{sessions.length}</span> recorded sessions
            </div>
            <div className="flex items-center gap-4 text-[11px]">
              <span className="flex items-center gap-1">
                <span className="w-2 h-2 rounded-full bg-[#4ADE80]" />
                Pass mark applied per scenario
              </span>
              <span className="flex items-center gap-1">
                <span className="w-2 h-2 rounded-full bg-[#F87171]" />
                Red highlight: failed
              </span>
              <span>Updated: {lastUpdated.toLocaleTimeString()}</span>
            </div>
          </div>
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

      {adminOpen && isAdmin && (
        <AdminAccessModal
          apiBaseUrl={API_BASE_URL}
          token={token}
          user={user}
          onClose={() => setAdminOpen(false)}
        />
      )}

      {/* Industrial Footer */}
      <footer className="mt-8 border-t border-[#1e2638] bg-[#0c0f16] py-4 text-center text-xs font-mono text-slate-500">
        <div className="max-w-[1600px] mx-auto px-4 flex flex-col sm:flex-row items-center justify-between gap-2">
          <div className="flex items-center gap-2">
            <span className="w-2 h-2 rounded-full bg-[#FFD966]" />
            <span>CoalMineVR Telemetry Engine • Android VR/AR Client Sync</span>
          </div>
          <div>Offline-First Field Training Infrastructure</div>
        </div>
      </footer>
    </div>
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
        <div className="h-2 w-full hazard-stripes border-b border-[#232b3d]" />
        <div className="flex-1 flex flex-col items-center justify-center gap-4">
          <div className="p-3 bg-[#1a2030] border border-[#FFD966]/40 rounded-xl text-[#FFD966]">
            <HardHat className="w-9 h-9 stroke-[2.2]" />
          </div>
          <div className="flex items-center gap-2 text-xs font-mono text-slate-400 tracking-widest">
            <RefreshCw className="w-4 h-4 animate-spin text-[#FFD966]" />
            VERIFYING SESSION...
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
