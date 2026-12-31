import { useEffect, useMemo, useState } from 'react';
import { Table, Button, Modal, Form, Select, InputNumber, DatePicker, Input, Space, Tag, Popconfirm, Switch, Alert, message, Typography, Divider } from 'antd';
import { PlusOutlined, CheckCircleOutlined, StopOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination, formatCurrency } from '../api/client';
import { SEARCHABLE_SELECT_PROPS, CURRENCY_INPUT_PROPS, matchesSearch, renderRemainingLifeTag, preventTableEnterSubmit } from '../utils/search';

const { Title } = Typography;

export default function StockReservationsPage() {
  const [list, setList] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(DEFAULT_PAGE_SIZE);
  const [search, setSearch] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');
  const [warehouses, setWarehouses] = useState([]);
  const [customers, setCustomers] = useState([]);
  const [batches, setBatches] = useState([]);
  const [modalOpen, setModalOpen] = useState(false);
  const [selectedWarehouseId, setSelectedWarehouseId] = useState(null);
  const [form] = Form.useForm();

  // Keyed by batchId -> { quantity, unitPrice }
  const [entries, setEntries] = useState({});
  const [itemSearch, setItemSearch] = useState('');
  const [onlySelected, setOnlySelected] = useState(false);
  const [tablePage, setTablePage] = useState(1);
  const [tablePageSize, setTablePageSize] = useState(5);

  const loadOptions = async () => {
    const [wRes, cRes, bRes] = await Promise.all([
      client.get('/warehouses/options'),
      client.get('/customers/options'),
      client.get('/products/batches', { params: { inStockOnly: true } }),
    ]);
    setWarehouses(wRes.data);
    setCustomers(cRes.data);
    setBatches(bRes.data);
  };

  const loadList = async () => {
    const { data } = await client.get('/stockreservations', {
      params: { search: appliedSearch || undefined, page, pageSize },
    });
    setList(data.items);
    setTotalCount(data.totalCount);
  };

  const loadData = async () => {
    await Promise.all([loadList(), loadOptions()]);
  };

  useEffect(() => { loadOptions(); }, []);
  useEffect(() => { loadList(); }, [page, pageSize, appliedSearch]);

  const availBatches = useMemo(
    () => batches.filter((b) => selectedWarehouseId && b.warehouseId === selectedWarehouseId && b.availableQuantity > 0),
    [batches, selectedWarehouseId],
  );

  const updateEntry = (batchId, patch) => {
    setEntries((prev) => ({
      ...prev,
      [batchId]: { ...(prev[batchId] || {}), ...patch },
    }));
  };

  const selectedBatches = useMemo(
    () => availBatches.map((b) => ({ batch: b, entry: entries[b.id] })).filter(({ entry }) => entry && Number(entry.quantity) > 0),
    [availBatches, entries],
  );

  const filteredBatches = useMemo(() => {
    return availBatches.filter((b) => {
      if (onlySelected && !(entries[b.id] && Number(entries[b.id].quantity) > 0)) return false;
      if (!itemSearch.trim()) return true;
      return matchesSearch(`${b.productSku || ''} ${b.productName} ${b.batchCode} ${b.barcode}`, itemSearch);
    });
  }, [availBatches, entries, onlySelected, itemSearch]);

  const openCreateModal = () => {
    setSelectedWarehouseId(null);
    setEntries({});
    setItemSearch('');
    setOnlySelected(false);
    setTablePage(1);
    form.resetFields();
    form.setFieldsValue({ expiresAt: dayjs().add(3, 'day') });
    setModalOpen(true);
  };

  const handleCreate = async (values) => {
    try {
      if (selectedBatches.length === 0) {
        message.error('Vui lòng nhập số lượng giữ chỗ (> 0) cho ít nhất 1 lô hàng.');
        return;
      }
      await client.post('/stockreservations', {
        warehouseId: values.warehouseId,
        customerId: values.customerId,
        expiresAt: values.expiresAt ? values.expiresAt.toISOString() : null,
        note: values.note,
        details: selectedBatches.map(({ batch, entry }) => ({
          inventoryBatchId: batch.id,
          quantity: Number(entry.quantity),
          unitPrice: entry.unitPrice != null ? Number(entry.unitPrice) : batch.salePrice,
        })),
      });
      message.success('Đã tạo đơn đặt hàng & giữ chỗ tồn kho!');
      setModalOpen(false);
      form.resetFields();
      setEntries({});
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi tạo đơn giữ chỗ');
    }
  };

  const handleFulfill = async (id) => {
    try {
      const { data } = await client.post(`/stockreservations/${id}/fulfill`);
      message.success(data.message);
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi xuất kho');
    }
  };

  const handleCancel = async (id) => {
    try {
      const { data } = await client.post(`/stockreservations/${id}/cancel`);
      message.success(data.message);
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi hủy giữ chỗ');
    }
  };

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16, flexWrap: 'wrap', gap: 8 }}>
        <Title level={4} style={{ margin: 0 }}>Đặt hàng trước & Dự giữ Tồn kho (Stock Reservation)</Title>
        <Space>
          <Input.Search
            placeholder="Tìm mã đơn, KH..."
            value={search}
            onChange={(e) => { setSearch(e.target.value); if (!e.target.value) { setPage(1); setAppliedSearch(''); } }}
            onSearch={(v) => { setPage(1); setAppliedSearch(v.trim()); }}
            style={{ width: 220 }}
            allowClear
          />
          <Button type="primary" icon={<PlusOutlined />} onClick={openCreateModal}>Tạo đơn giữ chỗ</Button>
        </Space>
      </div>

      <Table
        dataSource={list}
        rowKey="id"
        pagination={buildTablePagination(page, pageSize, totalCount, (p, ps) => { setPage(p); setPageSize(ps); })}
        expandable={{
          expandedRowRender: (r) => (
            <Table
              dataSource={r.details}
              rowKey="id"
              pagination={false}
              size="small"
              columns={[
                { title: 'SKU', dataIndex: 'productSku', width: 90 },
                { title: 'Sản phẩm', dataIndex: 'productName' },
                { title: 'Mã lô', dataIndex: 'batchCode', width: 150 },
                { title: 'SL giữ chỗ', dataIndex: 'quantity', align: 'right' },
                { title: 'Đơn giá', dataIndex: 'unitPrice', align: 'right', render: formatCurrency },
                { title: 'Thành tiền', dataIndex: 'totalPrice', align: 'right', render: formatCurrency },
              ]}
            />
          ),
        }}
        columns={[
          { title: 'Mã đơn', dataIndex: 'code', width: 170 },
          { title: 'Ngày đặt', dataIndex: 'reservationDate', render: (v) => dayjs(v).format('DD/MM/YYYY HH:mm') },
          { title: 'Hạn giữ', dataIndex: 'expiresAt', render: (v) => v ? dayjs(v).format('DD/MM/YYYY') : '-' },
          { title: 'Kho', dataIndex: 'warehouseName' },
          { title: 'Khách hàng', dataIndex: 'customerName' },
          { title: 'Tổng tiền', dataIndex: 'totalAmount', align: 'right', render: formatCurrency },
          {
            title: 'Trạng thái',
            dataIndex: 'status',
            render: (s) => {
              const map = { Pending: { c: 'orange', t: 'Đang giữ chỗ' }, Fulfilled: { c: 'green', t: 'Đã xuất kho' }, Cancelled: { c: 'default', t: 'Đã hủy' }, AwaitingApproval: { c: 'blue', t: 'Chờ duyệt xuất' }, Expired: { c: 'default', t: 'Hết hạn' } };
              const info = map[s] || { c: 'default', t: s };
              return <Tag color={info.c}>{info.t}</Tag>;
            },
          },
          {
            title: 'Thao tác',
            width: 190,
            render: (_, r) => ['Pending', 'AwaitingApproval'].includes(r.status) && (
              <Space>
                {r.status === 'Pending' && <Popconfirm title="Lập phiếu xuất chờ duyệt cho đơn này?" onConfirm={() => handleFulfill(r.id)}>
                  <Button size="small" type="primary" icon={<CheckCircleOutlined />}>Lập phiếu xuất</Button>
                </Popconfirm>}
                <Popconfirm title="Hủy đơn và giải phóng tồn giữ chỗ?" onConfirm={() => handleCancel(r.id)}>
                  <Button size="small" danger icon={<StopOutlined />}>Hủy</Button>
                </Popconfirm>
              </Space>
            ),
          },
        ]}
      />

      <Modal
        title="Đặt hàng trước & Giữ chỗ Tồn kho (Nhập SL trực tiếp trên bảng — chỉ lưu dòng SL > 0)"
        open={modalOpen}
        onCancel={() => setModalOpen(false)}
        onOk={() => form.submit()}
        width={1020}
        okText={`Giữ chỗ ngay (${selectedBatches.length} lô)`}
        cancelText="Hủy"
      >
        <Form form={form} layout="vertical" onFinish={handleCreate}>
          <Space style={{ width: '100%' }} size="middle" wrap>
            <Form.Item name="warehouseId" label="Kho giữ hàng" rules={[{ required: true, message: 'Chọn kho giữ hàng' }]} style={{ width: 230 }}>
              <Select
                {...SEARCHABLE_SELECT_PROPS}
                placeholder="Chọn kho giữ hàng"
                options={warehouses.map((w) => ({ value: w.id, label: w.name }))}
                onChange={(val) => { setSelectedWarehouseId(val); setEntries({}); setTablePage(1); }}
              />
            </Form.Item>
            <Form.Item name="customerId" label="Khách hàng" rules={[{ required: true, message: 'Chọn khách hàng' }]} style={{ width: 280 }}>
              <Select {...SEARCHABLE_SELECT_PROPS} placeholder="Chọn khách hàng" options={customers.map((c) => ({ value: c.id, label: c.name }))} />
            </Form.Item>
            <Form.Item name="expiresAt" label="Hạn giữ chỗ" style={{ width: 190 }}>
              <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
            </Form.Item>
          </Space>

          <Divider orientation="left" style={{ margin: '8px 0 12px' }}>Chi tiết lô hàng giữ chỗ</Divider>

          {!selectedWarehouseId ? (
            <Alert type="info" showIcon message="Vui lòng chọn Kho giữ hàng trước để hiển thị các lô còn tồn khả dụng." />
          ) : (
            <div onKeyDown={preventTableEnterSubmit}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 10, flexWrap: 'wrap', gap: 8 }}>
                <Space wrap>
                  <Input.Search
                    placeholder="Tìm theo sản phẩm, mã lô, mã vạch..."
                    value={itemSearch}
                    onChange={(e) => { setItemSearch(e.target.value); setTablePage(1); }}
                    style={{ width: 300 }}
                    allowClear
                  />
                  <Space size={6}>
                    <Switch checked={onlySelected} onChange={(v) => { setOnlySelected(v); setTablePage(1); }} />
                    <span>Chỉ xem lô đã nhập ({selectedBatches.length})</span>
                  </Space>
                </Space>
                <Tag color="blue">Đã chọn: <b>{selectedBatches.length}</b> lô</Tag>
              </div>

              <Table
                dataSource={filteredBatches}
                rowKey="id"
                size="small"
                pagination={{
                  current: tablePage,
                  pageSize: tablePageSize,
                  showSizeChanger: true,
                  pageSizeOptions: ['5', '10', '20'],
                  showTotal: (t) => `Tổng ${t} lô khả dụng`,
                  onChange: (p, ps) => { setTablePage(p); setTablePageSize(ps); },
                }}
                columns={[
                  { title: 'Sản phẩm', dataIndex: 'productName' },
                  {
                    title: 'Mã lô / Mã vạch',
                    width: 180,
                    render: (_, b) => (
                      <div style={{ fontSize: 12 }}>
                        <div><b>{b.batchCode}</b></div>
                        <div style={{ color: '#666' }}>BC: {b.barcode}</div>
                      </div>
                    ),
                  },
                  {
                    title: 'Hạn SD / Vòng đời',
                    width: 140,
                    render: (_, b) => {
                      const lifeTag = renderRemainingLifeTag(b.remainingLifePercent, b.isExpired);
                      return (
                        <div style={{ fontSize: 12 }}>
                          <div>{b.expiryDate ? dayjs(b.expiryDate).format('DD/MM/YYYY') : 'Không HSD'}</div>
                          {lifeTag && <Tag color={lifeTag.color} style={{ fontSize: 11 }}>{lifeTag.text}</Tag>}
                        </div>
                      );
                    },
                  },
                  {
                    title: 'Khả dụng (Giữ chỗ)',
                    align: 'right',
                    width: 130,
                    render: (_, b) => (
                      <Space size={4}>
                        <Tag color="green">{b.availableQuantity}</Tag>
                        {b.reservedQuantity > 0 && <Tag color="orange">Giữ: {b.reservedQuantity}</Tag>}
                      </Space>
                    ),
                  },
                  {
                    title: 'SL giữ chỗ',
                    width: 100,
                    render: (_, b) => (
                      <InputNumber
                        size="small"
                        min={0}
                        max={b.availableQuantity}
                        style={{ width: '100%' }}
                        placeholder="0"
                        value={entries[b.id]?.quantity ?? null}
                        onChange={(v) => updateEntry(b.id, { quantity: v, unitPrice: entries[b.id]?.unitPrice ?? b.salePrice })}
                      />
                    ),
                  },
                  {
                    title: 'Đơn giá (VNĐ)',
                    width: 135,
                    render: (_, b) => (
                      <InputNumber
                        {...CURRENCY_INPUT_PROPS}
                        size="small"
                        min={0}
                        style={{ width: '100%' }}
                        value={entries[b.id]?.unitPrice ?? b.salePrice}
                        onChange={(v) => updateEntry(b.id, { unitPrice: v })}
                      />
                    ),
                  },
                ]}
              />
            </div>
          )}

          <Form.Item name="note" label="Ghi chú" style={{ marginTop: 12 }}><Input placeholder="Ghi chú đơn giữ chỗ..." /></Form.Item>
        </Form>
      </Modal>
    </div>
  );
}
