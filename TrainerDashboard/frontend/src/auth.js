import axios from 'axios';

// Normalize the API base so a trailing slash in VITE_API_URL does not create "//api" paths.
// An empty value (or "/") means "same origin", which is what the single-project
// Vercel deployment uses because the API and dashboard share one URL.
const RAW_API_URL = import.meta.env.VITE_API_URL;
export const API_BASE_URL = (
  RAW_API_URL === undefined || RAW_API_URL === null ? 'http://localhost:3000' : RAW_API_URL
).replace(/\/+$/, '');

const TOKEN_KEY = 'cmvr_auth_token';
const USER_KEY = 'cmvr_auth_user';

export function getStoredToken() {
  try {
    return localStorage.getItem(TOKEN_KEY) || '';
  } catch {
    return '';
  }
}

export function getStoredUser() {
  try {
    const raw = localStorage.getItem(USER_KEY);
    return raw ? JSON.parse(raw) : null;
  } catch {
    return null;
  }
}

export function setStoredAuth(token, user) {
  try {
    if (token) localStorage.setItem(TOKEN_KEY, token);
    if (user) localStorage.setItem(USER_KEY, JSON.stringify(user));
  } catch {
    // Storage may be blocked in private mode; the in-memory session still works.
  }
}

export function clearStoredAuth() {
  try {
    localStorage.removeItem(TOKEN_KEY);
    localStorage.removeItem(USER_KEY);
  } catch {
    // Ignore storage errors.
  }
}

export function applyAuthHeader(token) {
  if (token) {
    axios.defaults.headers.common.Authorization = `Bearer ${token}`;
  } else {
    delete axios.defaults.headers.common.Authorization;
  }
}

export function authHeaders(token) {
  return token ? { Authorization: `Bearer ${token}` } : {};
}
