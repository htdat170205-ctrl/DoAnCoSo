import { Form, Select } from 'antd';
import { SEARCHABLE_SELECT_PROPS } from '../utils/search';

export function unitFactor(productId, unitId, conversions) {
  return conversions.find(c => c.productId === productId && c.unitId === unitId)?.factor || 1;
}

export function convertLines(details, getProductId, conversions, priceFields) {
  return details.map(line => {
    const { inputUnitId, ...result } = line;
    const factor = unitFactor(getProductId(line), inputUnitId, conversions);
    const quantity = line.quantity * factor;
    if (Math.abs(quantity * 100 - Math.round(quantity * 100)) > 0.000001)
      throw new Error('Số lượng sau quy đổi chỉ được có tối đa 2 chữ số thập phân.');
    result.quantity = Math.round(quantity * 100) / 100;
    for (const field of priceFields) {
      if (line[field] != null) result[field] = Math.round(line[field] / factor * 100) / 100;
    }
    return result;
  });
}

export default function UnitSelector({ form, index, productId, products, conversions, priceFields }) {
  const details = Form.useWatch('details', { form, preserve: true });
  const line = details?.[index];
  const product = products.find(p => p.id === productId);
  const alternatives = conversions.filter(c => c.productId === productId);
  if (!product || !alternatives.length) return null;
  const change = unitId => {
    const oldFactor = unitFactor(productId, line?.inputUnitId, conversions);
    const newFactor = unitFactor(productId, unitId, conversions);
    form.setFieldValue(['details', index, 'inputUnitId'], unitId);
    for (const field of priceFields) {
      if (line?.[field] != null)
        form.setFieldValue(['details', index, field], Math.round(line[field] / oldFactor * newFactor * 100) / 100);
    }
  };
  return <Select {...SEARCHABLE_SELECT_PROPS} style={{ width: 125 }} value={line?.inputUnitId || product.unitId}
    options={[{ value: product.unitId, label: product.unitName }, ...alternatives.map(c => ({
      value: c.unitId, label: `${c.unitName} ×${c.factor}`
    }))]} onChange={change} />;
}

