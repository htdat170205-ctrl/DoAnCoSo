import { useEffect, useMemo, useState } from 'react';
import { Button, Divider, Form, Input, InputNumber, Modal, Select, Space, Switch, Table, Tag, message } from 'antd';
import { StopOutlined, LockOutlined } from '@ant-design/icons';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination, formatCurrency } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { SEARCHABLE_SELECT_PROPS, CURRENCY_INPUT_PROPS, matchesSearch, preventTableEnterSubmit } from '../utils/search';

const STATUS_META = {
  Open: { color: 'blue', label: 'Chưa nhận' },
  Partial: { color: 'orange', label: 'Nhận một phần' },
  Received: { color: 'green', label: 'Đã nhận đủ' },
  Closed: { color: 'purple', label: 'Đã đóng' },
  Cancelled: { color: 'default', label: 'Đã hủy' },
};

export default function PurchaseOrdersPage() {
  const { hasRole } = useAuth();
  const [orders, setOrders] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(DEFAULT_PAGE_SIZE);
  const [search, setSearch] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState(undefined);
  const [products, setProducts] = useState([]);
  const [units, setUnits] = useState([]);
  const [conversions, setConversions] = useState([]);
  const [suppliers, setSuppliers] = useState([]);
  const [warehouses, setWarehouses] = useState([]);
  const [modal, setModal] = useState('');
  const [actionModal, setActionModal] = useState({ open: false, mode: 'cancel', order: null });
  const [form] = Form.useForm();
  const [conversionForm] = Form.useForm();
  const [actionForm] = Form.useForm();

  // Keyed by productId -> { unitId, quantity, unitPrice }
  const [entries, setEntries] = useState({});
  const [productSearch, setProductSearch] = useState('');
  const [onlySelected, setOnlySelected] = useState(false);
  const [tablePage, setTablePage] = useState(1);
  const [tablePageSize, setTablePageSize] = useState(5);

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
        params: { status: statusFilter || undefined, search: appliedSearch || undefined, page, pageSize },
      });
      setOrders(data.items);
      setTotalCount(data.totalCount);
    } catch { message.error('Không tải được dữ liệu đơn mua hàng.'); }
  };

  const load = async () => {
    await Promise.all([loadOrders(), loadOptions()]);
  };

  useEffect(() => { loadOptions(); }, []);
  useEffect(() => { loadOrders(); }, [page, pageSize, appliedSearch, statusFilter]);

  const unitOptions = (product) => {
    if (!product) return [];
    return [
      { value: product.unitId, label: `${product.unitName} (cơ sở)` },
      ...conversions
        .filter((c) => c.productId === product.id)
        .map((c) => ({ value: c.unitId, label: `${c.unitName} (×${c.factor})` })),
    ];
  };

  const getFactor = (product, unitId) => {
    if (!product) return 1;
    if (!unitId || product.unitId === unitId) return 1;
    return conversions.find((c) => c.productId === product.id && c.unitId === unitId)?.factor || 1;
  };

  const updateEntry = (productId, patch) => {
    setEntries((prev) => ({
      ...prev,
      [productId]: { ...(prev[productId] || {}), ...patch },
    }));
  };

  const selectedLines = useMemo(
    () => products.map((p) => ({ product: p, entry: entries[p.id] })).filter(({ entry }) => entry && Number(entry.quantity) > 0),
    [products, entries],
  );

  const filteredProducts = useMemo(() => {
    return products.filter((p) => {
      if (onlySelected && !(entries[p.id] && Number(entries[p.id].quantity) > 0)) return false;
      if (!productSearch.trim()) return true;
      return matchesSearch(`${p.sku} ${p.name} ${p.unitName || ''}`, productSearch);
    });
  }, [products, entries, onlySelected, productSearch]);

  const totalOrderAmount = useMemo(() => {
    return selectedLines.reduce((sum, { entry }) => sum + Number(entry.quantity || 0) * Number(entry.unitPrice || 0), 0);
  }, [selectedLines]);

  const openOrderModal = () => {
    form.resetFields();
    setEntries({});
    setProductSearch('');
    setOnlySelected(false);
    setTablePage(1);
    setModal('order');
  };

  const saveOrder = async (v) => {
    try {
      if (selectedLines.length === 0) {
        message.error('Vui lòng nhập số lượng đặt (> 0) cho ít nhất 1 sản phẩm.');
        return;
      }
      const lines = selectedLines.map(({ product, entry }) => ({
        productId: product.id,
        unitId: entry.unitId || product.unitId,
        quantity: Number(entry.quantity),
        unitPrice: Number(entry.unitPrice || 0),
      }));
      await client.post('/purchaseorders', {
        supplierId: v.supplierId,
        warehouseId: v.warehouseId,
        note: v.note,
        lines,
      });
      message.success('Đã tạo đơn mua hàng.');
      setModal('');
      form.resetFields();
      setEntries({});
      load();
    } catch (e) {
      message.error(e.response?.data?.message || 'Không tạo được đơn.');
    }
  };

  const saveConversion = async (v) => {
    try {
      await client.put(`/purchaseorders/conversions/${v.productId}`, { unitId: v.unitId, factor: v.factor });
      message.success('Đã lưu hệ số quy đổi.');
      setModal('');
      conversionForm.resetFields();
      load();
    } catch (e) {
      message.error(e.response?.data?.message || 'Không lưu được quy đổi.');
    }
  };

  const openActionModal = (mode, order) => {
    actionForm.resetFields();
    setActionModal({ open: true, mode, order });
  };

  const submitAction = async (values) => {
    const { mode, order } = actionModal;
    try {
      const { data } = await client.post(`/purchaseorders/${order.id}/${mode}`, { reason: values.reason });
      message.success(data.message || 'Đã cập nhật đơn mua hàng.');
      setActionModal({ open: false, mode: 'cancel', order: null });
      actionForm.resetFields();
      load();
    } catch (e) {
      message.error(e.response?.data?.message || 'Không thể xử lý đơn mua hàng.');
    }
  };

  const productOptions = products.map((p) => ({ value: p.id, label: `${p.sku} - ${p.name}` }));

  return <div>
    <Space style={{ marginBottom: 16 }} wrap>
      <h2 style={{ margin: 0 }}>Đơn mua hàng</h2>
      <Input.Search
        placeholder="Tìm mã đơn, NCC, kho, lý do..."
        value={search}
        onChange={(e) => { setSearch(e.target.value); if (!e.target.value) { setPage(1); setAppliedSearch(''); } }}
        onSearch={(v) => { setPage(1); setAppliedSearch(v.trim()); }}
        style={{ width: 230 }}
        allowClear
      />
      <Select
        {...SEARCHABLE_SELECT_PROPS}
        placeholder="Tất cả trạng thái"
        allowClear
        style={{ width: 160 }}
        value={statusFilter}
        onChange={(v) => { setPage(1); setStatusFilter(v); }}
        options={[
          { value: 'Open', label: 'Chưa nhận' },
          { value: 'Partial', label: 'Nhận một phần' },
          { value: 'Received', label: 'Đã nhận đủ' },
          { value: 'Closed', label: 'Đã đóng' },
          { value: 'Cancelled', label: 'Đã hủy' },
        ]}
      />
      {hasRole('Admin', 'Warehouse') && <>
        <Button type="primary" onClick={openOrderModal}>Tạo đơn mua hàng</Button>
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
      { title: 'Kho', dataIndex: 'warehouseName' },
      { title: 'Trạng thái', dataIndex: 'status', render: s => {
        const meta = STATUS_META[s] || { color: 'default', label: s };
        return <Tag color={meta.color}>{meta.label}</Tag>;
      } },
      { title: 'Ghi chú / Lý do hủy - đóng', render: (_, r) => (
        <div style={{ fontSize: 12 }}>
          {r.note && <div>{r.note}</div>}
          {r.statusReason && <div style={{ color: '#cf1322' }}>Lý do: {r.statusReason}{r.statusChangedBy ? ` (${r.statusChangedBy})` : ''}</div>}
        </div>
      ) },
      ...(hasRole('Admin') ? [{
        title: 'Thao tác',
        width: 140,
        render: (_, r) => (
          <Space>
            {r.status === 'Open' && (
              <Button size="small" danger icon={<StopOutlined />} onClick={() => openActionModal('cancel', r)}>Hủy đơn</Button>
            )}
            {r.status === 'Partial' && (
              <Button size="small" icon={<LockOutlined />} onClick={() => openActionModal('close', r)}>Đóng đơn</Button>
            )}
          </Space>
        ),
      }] : [])
    ]} />

    <Modal
      title="Tạo đơn mua hàng (Nhập số lượng trực tiếp trên bảng — chỉ lưu dòng SL > 0)"
      open={modal === 'order'}
      onCancel={() => setModal('')}
      onOk={() => form.submit()}
      width={1060}
      okText={`Lưu đơn mua (${selectedLines.length} SP)`}
      cancelText="Hủy"
    >
      <Form form={form} layout="vertical" onFinish={saveOrder}>
        <Space style={{ width: '100%' }} size="middle" wrap>
          <Form.Item name="supplierId" label="Nhà cung cấp" rules={[{ required: true, message: 'Chọn nhà cung cấp' }]} style={{ width: 280 }}>
            <Select {...SEARCHABLE_SELECT_PROPS} placeholder="Chọn nhà cung cấp" options={suppliers.map(s => ({ value: s.id, label: s.name }))} />
          </Form.Item>
          <Form.Item name="warehouseId" label="Kho nhận" rules={[{ required: true, message: 'Chọn kho nhận' }]} style={{ width: 240 }}>
            <Select {...SEARCHABLE_SELECT_PROPS} placeholder="Chọn kho nhận" options={warehouses.map(w => ({ value: w.id, label: w.name }))} />
          </Form.Item>
          <Form.Item name="note" label="Ghi chú" style={{ width: 420 }}>
            <Input placeholder="Ghi chú đơn mua hàng..." />
          </Form.Item>
        </Space>

        <Divider orientation="left" style={{ margin: '8px 0 12px' }}>Bảng chọn sản phẩm đặt mua</Divider>

        <div onKeyDown={preventTableEnterSubmit}>
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 10, flexWrap: 'wrap', gap: 8 }}>
            <Space wrap>
              <Input.Search
                placeholder="Tìm nhanh sản phẩm theo SKU hoặc tên..."
                value={productSearch}
                onChange={(e) => { setProductSearch(e.target.value); setTablePage(1); }}
                style={{ width: 300 }}
                allowClear
              />
              <Space size={6}>
                <Switch checked={onlySelected} onChange={(v) => { setOnlySelected(v); setTablePage(1); }} />
                <span>Chỉ xem dòng đã nhập ({selectedLines.length})</span>
              </Space>
            </Space>
            <Space>
              <Tag color="blue">Đã chọn: <b>{selectedLines.length}</b> SP</Tag>
              <Tag color="green">Tổng dự kiến: <b>{formatCurrency(totalOrderAmount)}</b></Tag>
            </Space>
          </div>

          <Table
            dataSource={filteredProducts}
            rowKey="id"
            size="small"
            pagination={{
              current: tablePage,
              pageSize: tablePageSize,
              showSizeChanger: true,
              pageSizeOptions: ['5', '10', '20'],
              showTotal: (t) => `Tổng ${t} sản phẩm (dữ liệu đã nhập được giữ khi tìm kiếm / chuyển trang)`,
              onChange: (p, ps) => { setTablePage(p); setTablePageSize(ps); },
            }}
            columns={[
              { title: 'SKU', dataIndex: 'sku', width: 90 },
              { title: 'Tên sản phẩm', dataIndex: 'name' },
              {
                title: 'Đơn vị mua',
                width: 170,
                render: (_, p) => (
                  <Select
                    {...SEARCHABLE_SELECT_PROPS}
                    size="small"
                    style={{ width: '100%' }}
                    value={entries[p.id]?.unitId || p.unitId}
                    options={unitOptions(p)}
                    onChange={(uid) => updateEntry(p.id, { unitId: uid })}
                  />
                ),
              },
              {
                title: 'SL đặt',
                width: 100,
                render: (_, p) => (
                  <InputNumber
                    size="small"
                    min={0}
                    style={{ width: '100%' }}
                    placeholder="0"
                    value={entries[p.id]?.quantity ?? null}
                    onChange={(v) => updateEntry(p.id, { quantity: v })}
                  />
                ),
              },
              {
                title: 'SL cơ sở',
                align: 'right',
                width: 90,
                render: (_, p) => {
                  const qty = Number(entries[p.id]?.quantity || 0);
                  if (qty <= 0) return '—';
                  const f = getFactor(p, entries[p.id]?.unitId);
                  return `${Math.round(qty * f * 100) / 100} ${p.unitName}`;
                },
              },
              {
                title: 'Đơn giá / ĐV mua (VNĐ)',
                width: 155,
                render: (_, p) => (
                  <InputNumber
                    {...CURRENCY_INPUT_PROPS}
                    size="small"
                    min={0}
                    style={{ width: '100%' }}
                    placeholder="0"
                    value={entries[p.id]?.unitPrice ?? null}
                    onChange={(v) => updateEntry(p.id, { unitPrice: v })}
                  />
                ),
              },
              {
                title: 'Thành tiền',
                align: 'right',
                width: 120,
                render: (_, p) => {
                  const e = entries[p.id];
                  const amt = Number(e?.quantity || 0) * Number(e?.unitPrice || 0);
                  return amt > 0 ? <b>{formatCurrency(amt)}</b> : '—';
                },
              },
            ]}
          />
        </div>
      </Form>
    </Modal>

    <Modal title="Hệ số quy đổi theo sản phẩm" open={modal === 'conversion'} onCancel={() => setModal('')} onOk={() => conversionForm.submit()} okText="Lưu" cancelText="Hủy">
      <Form form={conversionForm} layout="vertical" onFinish={saveConversion}>
        <Form.Item name="productId" label="Sản phẩm" rules={[{ required: true }]}>
          <Select {...SEARCHABLE_SELECT_PROPS} placeholder="Tìm và chọn sản phẩm" options={productOptions} />
        </Form.Item>
        <Form.Item name="unitId" label="Đơn vị mua" rules={[{ required: true }]}>
          <Select {...SEARCHABLE_SELECT_PROPS} placeholder="Tìm và chọn đơn vị mua" options={units.map(u => ({ value: u.id, label: u.name }))} />
        </Form.Item>
        <Form.Item name="factor" label="Số đơn vị cơ sở trong một đơn vị mua" rules={[{ required: true }]}><InputNumber min={0.0001} precision={4} style={{ width: '100%' }} /></Form.Item>
      </Form>
      <Table size="small" rowKey={c => `${c.productId}-${c.unitId}`} pagination={false} dataSource={conversions} columns={[
        { title: 'Sản phẩm', render: (_, c) => products.find(p => p.id === c.productId)?.name },
        { title: 'Đơn vị', dataIndex: 'unitName' }, { title: 'Hệ số', dataIndex: 'factor' }
      ]} />
    </Modal>

    <Modal
      title={actionModal.mode === 'cancel' ? `Hủy đơn mua hàng ${actionModal.order?.code || ''}` : `Đóng đơn mua hàng ${actionModal.order?.code || ''}`}
      open={actionModal.open}
      onCancel={() => setActionModal({ open: false, mode: 'cancel', order: null })}
      onOk={() => actionForm.submit()}
      okText={actionModal.mode === 'cancel' ? 'Xác nhận hủy đơn' : 'Xác nhận đóng đơn'}
      okButtonProps={{ danger: actionModal.mode === 'cancel' }}
      cancelText="Đóng"
    >
      <Form form={actionForm} layout="vertical" onFinish={submitAction}>
        <Form.Item
          name="reason"
          label={actionModal.mode === 'cancel' ? 'Lý do hủy đơn' : 'Lý do đóng đơn'}
          rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập lý do' }]}
        >
          <Input.TextArea rows={3} placeholder="Nhập lý do bắt buộc..." />
        </Form.Item>
      </Form>
    </Modal>
  </div>;
}
