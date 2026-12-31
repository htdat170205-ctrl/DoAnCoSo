export function normalizeVietnamese(value) {
  if (value === null || value === undefined) return '';
  return String(value)
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/đ/g, 'd')
    .replace(/Đ/g, 'D')
    .toLowerCase()
    .trim();
}

export function matchesSearch(text, query) {
  const q = normalizeVietnamese(query);
  if (!q) return true;
  return normalizeVietnamese(text).includes(q);
}

export function selectFilterOption(input, option) {
  const label = option?.label ?? option?.children ?? '';
  return matchesSearch(label, input);
}

export const SEARCHABLE_SELECT_PROPS = {
  showSearch: true,
  optionFilterProp: 'label',
  filterOption: selectFilterOption,
};

export function renderRemainingLifeTag(percent, isExpired) {
  if (percent === null || percent === undefined) return null;
  const rounded = Math.round(percent * 10) / 10;
  if (isExpired || rounded <= 0) {
    return { color: 'red', text: '0% (Hết hạn)' };
  }
  if (rounded < 10) {
    return { color: 'red', text: `${rounded}% (Cận hạn)` };
  }
  if (rounded < 25) {
    return { color: 'orange', text: `${rounded}%` };
  }
  return { color: 'green', text: `${rounded}%` };
}

export const CURRENCY_INPUT_PROPS = {
  formatter: (value) => (value === undefined || value === null || value === '' ? '' : `${value}`.replace(/\B(?=(\d{3})+(?!\d))/g, ',')),
  parser: (value) => (value ? value.replace(/,/g, '').replace(/[^\d.]/g, '') : ''),
};

export function preventTableEnterSubmit(e) {
  if (e.key === 'Enter' && e.target?.tagName === 'INPUT') {
    e.preventDefault();
  }
}
