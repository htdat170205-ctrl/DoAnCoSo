import { useEffect, useState } from 'react';
import { Button, Form, Input, InputNumber, Modal, Select, Space, Table, Tag, message } from 'antd';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination, formatCurrency } from '../api/client';
import { useAuth } from '../context/AuthContext';

export default function PurchaseOrdersPage() {
  const { hasRole } = useAuth();
  const [orders, setOrders] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(DEFAULT_PAGE_SIZE);
  const [search, setSearch] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');
  const [products, setProducts] = useState([]);
  const [units, setUnits] = useState([]);
  const [conversions, setConversions] = useState([]);
  const [suppliers, setSuppliers] = useState([]);
  const [warehouses, setWarehouses] = useState([]);
  const [modal, setModal] = useState('');
  const [form] = Form.useForm();
  const [conversionForm] = Form.useForm();
  const lines = Form.useWatch('lines', form) || [];

  const loadOptions = async () => {
    try {
      const [p, u, c, s, w] = await Promise.all([
        client.get('/products/options'),
        client.get('/units/options'),
        client.get('/purchaseorders/conversions'),
        client.get('/suppliers/options'),
        client.get('/warehouses/options'),
      ]);
      setProducts(p.data); setUnits(u.data); setConversions(c.data); setSuppliers(s.data); setWarehouses(w.data);
    } catch { message.error('Không tải được danh mục cho đơn mua hàng.'); }
  };

  const loadOrders = async () => {
    try {
      const { data } = await client.get('/purchaseorders', {
        params: { search: appliedSearch || undefined, page, pageSize },
      });
      setOrders(data.items);
      setTotalCount(data.totalCount);
    } catch { message.error('Không tải được dữ liệu đơn mua hàng.'); }
  };

  const load = async () => {
    await Promise.all([loadOrders(), loadOptions()]);
  };

  useEffect(() => { loadOptions(); }, []);
  useEffect(() => { loadOrders(); }, [page, pageSize, appliedSearch]);

  const unitOptions = (id) => {
    const p = products.find(x => x.id === id);
    if (!p) return [];
    return [{ value: p.unitId, label: p.unitName + ' (cơ sở)' }, ...conversions.filter(c => c.productId === id)
      .map(c => ({ value: c.unitId, label: `${c.unitName} (×${c.factor})` }))];
  };
  const factor = (l) => {
    const p = products.find(x => x.id === l?.productId);
    return p?.unitId === l?.unitId ? 1 : conversions.find(c => c.productId === l?.productId && c.unitId === l?.unitId)?.factor;
  };
  const saveOrder = async (v) => {
    try { await client.post('/purchaseorders', v); message.success('Đã tạo đơn mua hàng.'); setModal(''); form.resetFields(); load(); }
    catch (e) { message.error(e.response?.data?.message || 'Không tạo được đơn.'); }
  };
  const saveConversion = async (v) => {
    try { await client.put(`/purchaseorders/conversions/${v.productId}`, { unitId: v.unitId, factor: v.factor });
      message.success('Đã lưu hệ số quy đổi.'); setModal(''); conversionForm.resetFields(); load(); }
    catch (e) { message.error(e.response?.data?.message || 'Không lưu được quy đổi.'); }
  };
  const productOptions = products.map(p => ({ value: p.id, label: `${p.sku} - ${p.name}` }));
  return <div>
    <Space style={{ marginBottom: 16 }} wrap>
      <h2 style={{ margin: 0 }}>Đơn mua hàng</h2>
      <Input.Search
        placeholder="Tìm mã đơn, NCC, kho..."
        value={search}
        onChange={(e) => { setSearch(e.target.value); if (!e.target.value) { setPage(1); setAppliedSearch(''); } }}
        onSearch={(v) => { setPage(1); setAppliedSearch(v.trim()); }}
        style={{ width: 220 }}
        allowClear
      />
      {hasRole('Admin', 'Warehouse') && <>
        <Button type="primary" onClick={() => setModal('order')}>Tạo đơn mua hàng</Button>
        <Button onClick={() => setModal('conversion')}>Quy đổi đơn vị</Button>
      </>}
    </Space>
    <Table rowKey="id" dataSource={orders} pagination={buildTablePagination(page, pageSize, totalCount, (p, ps) => { setPage(p); setPageSize(ps); })} expandable={{ expandedRowRender: o => <Table rowKey={l => l.productId} pagination={false} dataSource={o.lines} columns={[
      { title: 'Sản phẩm', dataIndex: 'productName' }, { title: 'Đơn vị', dataIndex: 'unitName' },
      { title: 'SL đặt', dataIndex: 'quantity' }, { title: 'Hệ số', dataIndex: 'factor' },
      { title: 'SL cơ sở', render: (_, l) => l.quantity * l.factor },
      { title: 'Đã nhận (cơ sở)', dataIndex: 'receivedBaseQuantity' },
      { title: 'Đơn giá', dataIndex: 'unitPrice', render: formatCurrency }
    ]} /> }} columns={[
      { title: 'Mã đơn', dataIndex: 'code' }, { title: 'Nhà cung cấp', dataIndex: 'supplierName' },
      { title: 'Kho', dataIndex: 'warehouseName' }, { title: 'Trạng thái', dataIndex: 'status',
        render: s => <Tag color={s === 'Received' ? 'green' : 'blue'}>{{ Open: 'Chưa nhận', Partial: 'Nhận một phần', Received: 'Đã nhận đủ' }[s]}</Tag> }
    ]} />
    <Modal title="Tạo đơn mua hàng" open={modal === 'order'} onCancel={() => setModal('')} onOk={() => form.submit()} width={820}>
      <Form form={form} layout="vertical" onFinish={saveOrder} initialValues={{ lines: [{ quantity: 1, unitPrice: 0 }] }}>
        <Form.Item name="supplierId" label="Nhà cung cấp" rules={[{ required: true }]}><Select options={suppliers.map(s => ({ value: s.id, label: s.name }))} /></Form.Item>
        <Form.Item name="warehouseId" label="Kho nhận" rules={[{ required: true }]}><Select options={warehouses.map(w => ({ value: w.id, label: w.name }))} /></Form.Item>
        <Form.List name="lines">{(fields, { add, remove }) => <>
          {fields.map(({ key, name }) => <Space key={key} align="baseline" wrap>
            <Form.Item name={[name, 'productId']} rules={[{ required: true }]}><Select style={{ width: 210 }} placeholder="Sản phẩm" options={productOptions}
              onChange={id => form.setFieldValue(['lines', name, 'unitId'], products.find(p => p.id === id)?.unitId)} /></Form.Item>
            <Form.Item name={[name, 'unitId']} rules={[{ required: true }]}><Select style={{ width: 150 }} placeholder="Đơn vị" options={unitOptions(lines[name]?.productId)} /></Form.Item>
            <Form.Item name={[name, 'quantity']} rules={[{ required: true }]}><InputNumber min={0.0001} placeholder="SL" /></Form.Item>
            <Form.Item name={[name, 'unitPrice']} rules={[{ required: true }]}><InputNumber min={0} placeholder="Giá/đơn vị" /></Form.Item>
            <Button danger onClick={() => remove(name)}>Xóa</Button>
            <span>Quy đổi {factor(lines[name]) || '—'}</span>
          </Space>)}
          <Button onClick={() => add({ quantity: 1, unitPrice: 0 })}>Thêm dòng</Button>
        </>}</Form.List>
        <Form.Item name="note" label="Ghi chú"><Input /></Form.Item>
      </Form>
    </Modal>
    <Modal title="Hệ số quy đổi theo sản phẩm" open={modal === 'conversion'} onCancel={() => setModal('')} onOk={() => conversionForm.submit()}>
      <Form form={conversionForm} layout="vertical" onFinish={saveConversion}>
        <Form.Item name="productId" label="Sản phẩm" rules={[{ required: true }]}><Select options={productOptions} /></Form.Item>
        <Form.Item name="unitId" label="Đơn vị mua" rules={[{ required: true }]}><Select options={units.map(u => ({ value: u.id, label: u.name }))} /></Form.Item>
        <Form.Item name="factor" label="Số đơn vị cơ sở trong một đơn vị mua" rules={[{ required: true }]}><InputNumber min={0.0001} precision={4} /></Form.Item>
      </Form>
      <Table size="small" rowKey={c => `${c.productId}-${c.unitId}`} pagination={false} dataSource={conversions} columns={[
        { title: 'Sản phẩm', render: (_, c) => products.find(p => p.id === c.productId)?.name },
        { title: 'Đơn vị', dataIndex: 'unitName' }, { title: 'Hệ số', dataIndex: 'factor' }
      ]} />
    </Modal>
  </div>;
}
