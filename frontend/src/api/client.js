import axios from 'axios';

const API_URL = import.meta.env.VITE_API_URL || 'http://localhost:5000/api';

const client = axios.create({
  baseURL: API_URL,
});

client.interceptors.request.use((config) => {
  const token = localStorage.getItem('token');
  if (token) {
    config.headers.Authorization = `Bearer ${token}`;
  }
  return config;
});

let isRedirectingToLogin = false;

client.interceptors.response.use(
  (res) => res,
  (err) => {
    const status = err.response?.status;
    const requestUrl = err.config?.url || '';
    const isLoginRequest = requestUrl.includes('/auth/login');

    if (status === 401 && !isLoginRequest) {
      localStorage.removeItem('token');
      localStorage.removeItem('user');
      window.dispatchEvent(new CustomEvent('auth:unauthorized'));
      if (!window.location.pathname.includes('/login') && !isRedirectingToLogin) {
        isRedirectingToLogin = true;
        window.location.href = '/login';
      }
    } else if (
      status === 403 &&
      err.response?.data?.code === 'MUST_CHANGE_PASSWORD' &&
      !window.location.pathname.includes('/change-password') &&
      !window.location.pathname.includes('/login')
    ) {
      try {
        const saved = localStorage.getItem('user');
        if (saved) {
          const parsed = JSON.parse(saved);
          localStorage.setItem('user', JSON.stringify({ ...parsed, mustChangePassword: true }));
        }
      } catch {
        // ignore storage parse error
      }
      window.location.href = '/change-password';
    }
    return Promise.reject(err);
  }
);

export const DEFAULT_PAGE_SIZE = 20;

export const buildTablePagination = (page, pageSize, total, onChange) => ({
  current: page,
  pageSize,
  total,
  showSizeChanger: true,
  pageSizeOptions: ['10', '20', '50', '100'],
  showTotal: (t, range) => `${range[0]}-${range[1]} / ${t} bản ghi`,
  onChange: (nextPage, nextPageSize) => {
    onChange(nextPageSize !== pageSize ? 1 : nextPage, nextPageSize);
  },
});

export const formatCurrency = (val) =>
  new Intl.NumberFormat('vi-VN', { style: 'currency', currency: 'VND' }).format(Number(val || 0));

export default client;
