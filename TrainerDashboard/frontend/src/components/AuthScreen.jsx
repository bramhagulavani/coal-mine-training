import React, { useState } from 'react';
import axios from 'axios';
import {
  HardHat,
  LogIn,
  UserPlus,
  Mail,
  Lock,
  KeyRound,
  User,
  Eye,
  EyeOff,
  ArrowLeft,
  AlertTriangle,
  CheckCircle2,
  Loader2,
  ShieldCheck,
} from 'lucide-react';

const inputClass =
  'w-full bg-[#202630] border border-[#2b3548] rounded-md pl-9 pr-10 py-2.5 text-sm font-mono text-slate-100 placeholder-slate-500 focus:outline-none focus:border-[#FFD966] focus:ring-1 focus:ring-[#FFD966]/30 transition-colors';

function Spinner() {
  return <Loader2 className="w-4 h-4 animate-spin" />;
}

function Field({ icon: Icon, label, hint, children }) {
  return (
    <div>
      <label className="block text-xs font-mono  text-slate-400 mb-1.5">
        {label}
      </label>
      <div className="relative">
        <Icon className="w-4 h-4 text-slate-400 absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
        {children}
      </div>
      {hint && <p className="text-xs font-mono text-slate-400 mt-1.5 leading-relaxed">{hint}</p>}
    </div>
  );
}

function PasswordInput({ value, onChange, placeholder, autoComplete, name }) {
  const [visible, setVisible] = useState(false);
  return (
    <>
      <input
        type={visible ? 'text' : 'password'}
        name={name}
        value={value}
        onChange={onChange}
        placeholder={placeholder}
        autoComplete={autoComplete}
        className={inputClass}
        required
      />
      <button
        type="button"
        onClick={() => setVisible((v) => !v)}
        className="absolute right-3 top-1/2 -translate-y-1/2 text-slate-400 hover:text-[#FFD966] transition-colors"
        aria-label={visible ? 'Hide password' : 'Show password'}
        tabIndex={-1}
      >
        {visible ? <EyeOff className="w-4 h-4" /> : <Eye className="w-4 h-4" />}
      </button>
    </>
  );
}

export default function AuthScreen({ apiBaseUrl, onAuthenticated }) {
  const [mode, setMode] = useState('signin'); // signin | signup | forgot
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');

  // Shared form fields
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [showReset, setShowReset] = useState(false);

  // Sign up fields
  const [name, setName] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [accessToken, setAccessToken] = useState('');

  // Forgot password fields
  const [forgotEmail, setForgotEmail] = useState('');
  const [resetCode, setResetCode] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirmNewPassword, setConfirmNewPassword] = useState('');

  const resetMessages = () => {
    setError('');
    setNotice('');
  };

  const switchMode = (next) => {
    resetMessages();
    setShowReset(false);
    setMode(next);
  };

  const handleSignIn = async (e) => {
    e.preventDefault();
    resetMessages();
    if (!email.trim() || !password) {
      setError('Enter your email and password.');
      return;
    }
    setSubmitting(true);
    try {
      const res = await axios.post(
        `${apiBaseUrl}/api/auth/login`,
        { email: email.trim(), password },
        { timeout: 10000 }
      );
      if (res.data?.token && res.data?.user) {
        onAuthenticated(res.data.token, res.data.user);
      } else {
        setError('Unexpected response from server. Please try again.');
      }
    } catch (err) {
      setError(err.response?.data?.error || 'Unable to sign in. Check your connection and try again.');
    } finally {
      setSubmitting(false);
    }
  };

  const handleSignUp = async (e) => {
    e.preventDefault();
    resetMessages();
    if (!email.trim() || !password || !accessToken.trim()) {
      setError('Email, password, and an admin access token are required.');
      return;
    }
    if (password.length < 8) {
      setError('Password must be at least 8 characters long.');
      return;
    }
    if (password !== confirmPassword) {
      setError('Passwords do not match.');
      return;
    }
    setSubmitting(true);
    try {
      const res = await axios.post(
        `${apiBaseUrl}/api/auth/signup`,
        {
          name: name.trim(),
          email: email.trim(),
          password,
          accessToken: accessToken.trim(),
        },
        { timeout: 10000 }
      );
      if (res.data?.token && res.data?.user) {
        onAuthenticated(res.data.token, res.data.user);
      } else {
        setError('Unexpected response from server. Please try again.');
      }
    } catch (err) {
      setError(err.response?.data?.error || 'Unable to create account. Check your connection and try again.');
    } finally {
      setSubmitting(false);
    }
  };

  const handleForgotRequest = async (e) => {
    e.preventDefault();
    resetMessages();
    if (!forgotEmail.trim()) {
      setError('Enter the email linked to your account.');
      return;
    }
    setSubmitting(true);
    try {
      const res = await axios.post(
        `${apiBaseUrl}/api/auth/forgot-password`,
        { email: forgotEmail.trim() },
        { timeout: 10000 }
      );
      setNotice(
        res.data?.message ||
          'Reset request submitted. Ask an administrator for your reset code.'
      );
      setShowReset(true);
    } catch (err) {
      setError(err.response?.data?.error || 'Unable to submit reset request. Try again.');
    } finally {
      setSubmitting(false);
    }
  };

  const handleResetPassword = async (e) => {
    e.preventDefault();
    resetMessages();
    if (!resetCode.trim() || !newPassword) {
      setError('Enter the reset code and your new password.');
      return;
    }
    if (newPassword.length < 8) {
      setError('Password must be at least 8 characters long.');
      return;
    }
    if (newPassword !== confirmNewPassword) {
      setError('Passwords do not match.');
      return;
    }
    setSubmitting(true);
    try {
      const res = await axios.post(
        `${apiBaseUrl}/api/auth/reset-password`,
        {
          email: forgotEmail.trim(),
          code: resetCode.trim(),
          newPassword,
        },
        { timeout: 10000 }
      );
      setMode('signin');
      setShowReset(false);
      setEmail(forgotEmail.trim());
      setPassword('');
      setForgotEmail('');
      setResetCode('');
      setNewPassword('');
      setConfirmNewPassword('');
      setError('');
      setNotice(res.data?.message || 'Password updated. You can now sign in.');
    } catch (err) {
      setError(err.response?.data?.error || 'Unable to reset password. Check the code and try again.');
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="min-h-screen bg-[#090b10] text-slate-100 flex flex-col font-mono selection:bg-[#FFD966] selection:text-black relative overflow-hidden">
      <div className="flex-1 flex items-center justify-center p-4 relative z-10">
        <div className="w-full max-w-md">
          {/* Brand header */}
          <div className="flex flex-col items-center text-center mb-6">
            <div className="p-3 bg-[#1a2030] border border-[#FFD966]/40 rounded-xl shadow-inner text-[#FFD966] mb-3">
              <HardHat className="w-9 h-9 stroke-[2.2]" />
            </div>
            <h1 className="uppercase text-2xl sm:text-3xl font-extrabold tracking-wide font-mono text-slate-50">
              CoalMine<span className="text-[#FFD966] ">VR</span>
            </h1>
            <p className="text-[13px] sm:text-xs text-slate-400 font-mono  mt-1 flex items-center gap-2">

              Trainer dashboard
            </p>
          </div>

          {/* Card */}
          <div className="bg-[#121622] border border-[#232b3d] rounded-xl shadow-2xl overflow-hidden">
            <div className="hazard-stripes h-1" />
            <div className="p-6">
              {/* Alerts */}
              {error && (
                <div className="mb-4 p-3 bg-red-950/40 border border-red-700/50 rounded-md flex items-start gap-2 text-xs text-red-300 font-mono">
                  <AlertTriangle className="w-4 h-4 text-[#F87171] shrink-0 mt-0.5" />
                  <span>{error}</span>
                </div>
              )}
              {notice && (
                <div className="mb-4 p-3 bg-emerald-950/40 border border-emerald-700/50 rounded-md flex items-start gap-2 text-xs text-[#4ADE80] font-mono">
                  <CheckCircle2 className="w-4 h-4 shrink-0 mt-0.5" />
                  <span>{notice}</span>
                </div>
              )}

              {/* ================= Sign in ================= */}
              {mode === 'signin' && (
                <form onSubmit={handleSignIn} className="space-y-4">
                  <div>
                    <h2 className="uppercase text-xl font-semibold text-slate-100  flex items-center gap-2">
                      <ShieldCheck className="w-4 h-4 text-[#FFD966]" />
                      Sign in
                    </h2>
                    <p className="text-[13px] font-mono text-slate-400 mt-1">
                      Use your trainer or admin account.
                    </p>
                  </div>

                  <Field icon={Mail} label="Email Address">
                    <input
                      type="email"
                      value={email}
                      onChange={(e) => setEmail(e.target.value)}
                      placeholder="you@example.com"
                      autoComplete="email"
                      className={inputClass}
                      required
                    />
                  </Field>

                  <Field icon={Lock} label="Password">
                    <PasswordInput
                      name="password"
                      value={password}
                      onChange={(e) => setPassword(e.target.value)}
                      placeholder="••••••••"
                      autoComplete="current-password"
                    />
                  </Field>

                  <div className="flex justify-end">
                    <button
                      type="button"
                      onClick={() => {
                        resetMessages();
                        setForgotEmail(email);
                        setShowReset(false);
                        setMode('forgot');
                      }}
                      className="text-[13px] font-mono text-[#FFD966] hover:text-[#ffe38a] hover:underline transition-colors"
                    >
                      Forgot password?
                    </button>
                  </div>

                  <button
                    type="submit"
                    disabled={submitting}
                    className="w-full flex items-center justify-center gap-2 py-2.5 rounded-md bg-[#FFD966] hover:bg-[#ffe38a] text-black font-mono font-bold text-sm  transition-all shadow-md active:scale-[0.99] disabled:opacity-60"
                  >
                    {submitting ? <Spinner /> : <LogIn className="w-4 h-4" />}
                    {submitting ? 'Signing in…' : 'Sign in'}
                  </button>

                  <p className="text-center text-[13px] font-mono text-slate-400">
                    Need an account?{' '}
                    <button
                      type="button"
                      onClick={() => switchMode('signup')}
                      className="text-[#FFD966] hover:underline"
                    >
                      Sign up with an admin token
                    </button>
                  </p>
                </form>
              )}

              {/* ================= SIGN UP ================= */}
              {mode === 'signup' && (
                <form onSubmit={handleSignUp} className="space-y-4">
                  <div>
                    <h2 className="uppercase text-xl font-semibold text-slate-100  flex items-center gap-2">
                      <UserPlus className="w-4 h-4 text-[#FFD966]" />
                      Request dashboard access
                    </h2>
                    <p className="text-[13px] font-mono text-slate-400 mt-1">
                      Registration requires a single-use access token issued by an administrator.
                    </p>
                  </div>

                  <Field icon={User} label="Full Name">
                    <input
                      type="text"
                      value={name}
                      onChange={(e) => setName(e.target.value)}
                      placeholder="e.g. Mine Safety Officer"
                      autoComplete="name"
                      className={inputClass}
                    />
                  </Field>

                  <Field icon={Mail} label="Email Address">
                    <input
                      type="email"
                      value={email}
                      onChange={(e) => setEmail(e.target.value)}
                      placeholder="you@example.com"
                      autoComplete="email"
                      className={inputClass}
                      required
                    />
                  </Field>

                  <Field icon={Lock} label="Password" hint="Minimum 8 characters.">
                    <PasswordInput
                      name="new-password"
                      value={password}
                      onChange={(e) => setPassword(e.target.value)}
                      placeholder="Create a password"
                      autoComplete="new-password"
                    />
                  </Field>

                  <Field icon={Lock} label="Confirm Password">
                    <PasswordInput
                      name="confirm-password"
                      value={confirmPassword}
                      onChange={(e) => setConfirmPassword(e.target.value)}
                      placeholder="Repeat your password"
                      autoComplete="new-password"
                    />
                  </Field>

                  <Field
                    icon={KeyRound}
                    label="Admin Access Token"
                    hint="Paste the CMVR-XXXXXX-XXXXXX-XXXXXX-XXXXXX token generated from an admin's dashboard. It is single-use."
                  >
                    <input
                      type="text"
                      value={accessToken}
                      onChange={(e) => setAccessToken(e.target.value)}
                      placeholder="CMVR-XXXXXX-XXXXXX-XXXXXX-XXXXXX"
                      autoComplete="off"
                      spellCheck={false}
                      className={`${inputClass} `}
                      required
                    />
                  </Field>

                  <button
                    type="submit"
                    disabled={submitting}
                    className="w-full flex items-center justify-center gap-2 py-2.5 rounded-md bg-[#FFD966] hover:bg-[#ffe38a] text-black font-mono font-bold text-sm  transition-all shadow-md active:scale-[0.99] disabled:opacity-60"
                  >
                    {submitting ? <Spinner /> : <UserPlus className="w-4 h-4" />}
                    {submitting ? 'Creating account...' : 'Create account'}
                  </button>

                  <p className="text-center text-[13px] font-mono text-slate-400">
                    Already registered?{' '}
                    <button
                      type="button"
                      onClick={() => switchMode('signin')}
                      className="text-[#FFD966] hover:underline"
                    >
                      Back to sign in
                    </button>
                  </p>
                </form>
              )}

              {/* ================= FORGOT PASSWORD ================= */}
              {mode === 'forgot' && !showReset && (
                <form onSubmit={handleForgotRequest} className="space-y-4">
                  <button
                    type="button"
                    onClick={() => switchMode('signin')}
                    className="flex items-center gap-1.5 text-[13px] font-mono text-slate-400 hover:text-[#FFD966] transition-colors"
                  >
                    <ArrowLeft className="w-3.5 h-3.5" />
                    Back to sign in
                  </button>

                  <div>
                    <h2 className="uppercase text-xl font-semibold text-slate-100  flex items-center gap-2">
                      <KeyRound className="w-4 h-4 text-[#FFD966]" />
                      Recover password
                    </h2>
                    <p className="text-[13px] font-mono text-slate-400 mt-1 leading-relaxed">
                      Submit a reset request. An administrator will review it and give you a one-time
                      reset code to complete the change.
                    </p>
                  </div>

                  <Field icon={Mail} label="Account Email">
                    <input
                      type="email"
                      value={forgotEmail}
                      onChange={(e) => setForgotEmail(e.target.value)}
                      placeholder="you@example.com"
                      autoComplete="email"
                      className={inputClass}
                      required
                    />
                  </Field>

                  <button
                    type="submit"
                    disabled={submitting}
                    className="w-full flex items-center justify-center gap-2 py-2.5 rounded-md bg-[#FFD966] hover:bg-[#ffe38a] text-black font-mono font-bold text-sm  transition-all shadow-md active:scale-[0.99] disabled:opacity-60"
                  >
                    {submitting ? <Spinner /> : <KeyRound className="w-4 h-4" />}
                    {submitting ? 'Submitting...' : 'Request reset code'}
                  </button>
                </form>
              )}

              {mode === 'forgot' && showReset && (
                <form onSubmit={handleResetPassword} className="space-y-4">
                  <button
                    type="button"
                    onClick={() => {
                      resetMessages();
                      setShowReset(false);
                    }}
                    className="flex items-center gap-1.5 text-[13px] font-mono text-slate-400 hover:text-[#FFD966] transition-colors"
                  >
                    <ArrowLeft className="w-3.5 h-3.5" />
                    Request a different email
                  </button>

                  <div>
                    <h2 className="uppercase text-xl font-semibold text-slate-100  flex items-center gap-2">
                      <KeyRound className="w-4 h-4 text-[#FFD966]" />
                      Set new password
                    </h2>
                    <p className="text-[13px] font-mono text-slate-400 mt-1 leading-relaxed">
                      Enter the reset code provided by your administrator for{' '}
                      <span className="text-slate-300">{forgotEmail.trim()}</span>.
                    </p>
                  </div>

                  <Field
                    icon={KeyRound}
                    label="Reset Code"
                    hint="Codes look like RX-XXXXXXXX and expire 30 minutes after issue."
                  >
                    <input
                      type="text"
                      value={resetCode}
                      onChange={(e) => setResetCode(e.target.value)}
                      placeholder="RX-XXXXXXXX"
                      autoComplete="off"
                      spellCheck={false}
                      className={`${inputClass}  uppercase`}
                      required
                    />
                  </Field>

                  <Field icon={Lock} label="New Password" hint="Minimum 8 characters.">
                    <PasswordInput
                      name="reset-password"
                      value={newPassword}
                      onChange={(e) => setNewPassword(e.target.value)}
                      placeholder="Enter new password"
                      autoComplete="new-password"
                    />
                  </Field>

                  <Field icon={Lock} label="Confirm New Password">
                    <PasswordInput
                      name="reset-confirm-password"
                      value={confirmNewPassword}
                      onChange={(e) => setConfirmNewPassword(e.target.value)}
                      placeholder="Repeat new password"
                      autoComplete="new-password"
                    />
                  </Field>

                  <button
                    type="submit"
                    disabled={submitting}
                    className="w-full flex items-center justify-center gap-2 py-2.5 rounded-md bg-[#FFD966] hover:bg-[#ffe38a] text-black font-mono font-bold text-sm  transition-all shadow-md active:scale-[0.99] disabled:opacity-60"
                  >
                    {submitting ? <Spinner /> : <ShieldCheck className="w-4 h-4" />}
                    {submitting ? 'Updating password...' : 'Reset password'}
                  </button>
                </form>
              )}
            </div>

          </div>
        </div>
      </div>
    </div>
  );
}
