import { useEffect, useMemo, useState } from 'react';
import { Table, Button, Modal, Form, Select, InputNumber, Input, Space, Tag, Popconfirm, Switch, Alert, Divider, message, Typography } from 'antd';
import { PlusOutlined, CheckOutlined, CloseOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { SEARCHABLE_SELECT_PROPS, matchesSearch, preventTableEnterSubmit } from '../utils/search';

const { Title } = Typography;

const STATUS_META = {
  Pending: { color: 'gold', label: 'Chờ duyệt' },
  Approved: { color: 'green', label: 'Đã duyệt' },
  Rejected: { color: 'red', label: 'Đã từ chối' },
};

export default function StockAdjustmentPage() {
  const { hasRole } = useAuth();
  const [list, setList] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(DEFAULT_PAGE_SIZE);
  const [search, setSearch] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState(undefined);
  const [warehouses, setWarehouses] = useState([]);
  const [batches, setBatches] = useState([]);
  const [modalOpen, setModalOpen] = useState(false);
  const [rejectModal, setRejectModal] = useState({ open: false, adjustment: null });
  const [selectedWarehouseId, setSelectedWarehouseId] = useState(null);
  const [form] = Form.useForm();
  const [rejectForm] = Form.useForm();

  // Keyed by batchId -> actualQuantity (null/undefined means not counted/skipped; 0 IS counted!)
  const [entries, setEntries] = useState({});
  const [itemSearch, setItemSearch] = useState('');
  const [onlyEntered, setOnlyEntered] = useState(false);
  const [tablePage, setTablePage] = useState(1);
  const [tablePageSize, setTablePageSize] = useState(5);

  const loadOptions = async () => {
    const [wRes, bRes] = await Promise.all([
      client.get('/warehouses/options'),
      client.get('/products/batches', { params: { inStockOnly: false } }),
    ]);
    setWarehouses(wRes.data);
    setBatches(bRes.data);
  };

  const loadList = async () => {
    const { data } = await client.get('/stockadjustments', {
      params: { status: statusFilter || undefined, search: appliedSearch || undefined, page, pageSize },
    });
    setList(data.items);
    setTotalCount(data.totalCount);
  };

  const loadData = async () => {
    await Promise.all([loadList(), loadOptions()]);
  };

  useEffect(() => { loadOptions(); }, []);
  useEffect(() => { loadList(); }, [page, pageSize, appliedSearch, statusFilter]);

  const warehouseBatches = useMemo(
    () => batches.filter((b) => selectedWarehouseId && b.warehouseId === selectedWarehouseId),
    [batches, selectedWarehouseId],
  );

  const isEntered = (val) => val !== undefined && val !== null && val !== '';

  const enteredBatches = useMemo(
    () => warehouseBatches.map((b) => ({ batch: b, actual: entries[b.id] })).filter(({ actual }) => isEntered(actual)),
    [warehouseBatches, entries],
  );

  const filteredBatches = useMemo(() => {
    return warehouseBatches.filter((b) => {
      if (onlyEntered && !isEntered(entries[b.id])) return false;
      if (!itemSearch.trim()) return true;
      return matchesSearch(`${b.productSku || ''} ${b.productName} ${b.batchCode} ${b.barcode}`, itemSearch);
    });
  }, [warehouseBatches, entries, onlyEntered, itemSearch]);

  const openCreateModal = () => {
    setSelectedWarehouseId(null);
    setEntries({});
    setItemSearch('');
    setOnlyEntered(false);
    setTablePage(1);
    form.resetFields();
    setModalOpen(true);
  };

  const handleCreate = async (values) => {
    try {
      if (enteredBatches.length === 0) {
        message.error('Vui lòng nhập tồn thực tế cho ít nhất 1 lô hàng.');
        return;
      }
      const invalidReserved = enteredBatches.find(({ batch, actual }) => Number(actual) < Number(batch.reservedQuantity || 0));
      if (invalidReserved) {
        message.error(`Lô "${invalidReserved.batch.batchCode}" có tồn thực tế nhỏ hơn số lượng đang giữ chỗ (${invalidReserved.batch.reservedQuantity}).`);
        return;
      }
      const payload = {
        warehouseId: values.warehouseId,
        reason: values.reason,
        details: enteredBatches.map(({ batch, actual }) => ({
          inventoryBatchId: batch.id,
          actualQuantity: Number(actual),
        })),
      };
      await client.post('/stockadjustments', payload);
      message.success('Đã lập phiếu kiểm kê chờ duyệt!');
      setModalOpen(false);
      form.resetFields();
      setEntries({});
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi kiểm kê');
    }
  };

  const handleApprove = async (id) => {
    try {
      const { data } = await client.post(`/stockadjustments/${id}/approve`);
      message.success(data.message || 'Đã duyệt phiếu kiểm kê.');
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Không thể duyệt phiếu kiểm kê');
    }
  };

  const handleReject = async (values) => {
    try {
      const { data } = await client.post(`/stockadjustments/${rejectModal.adjustment.id}/reject`, { reason: values.reason });
      message.success(data.message || 'Đã từ chối phiếu kiểm kê.');
      setRejectModal({ open: false, adjustment: null });
      rejectForm.resetFields();
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Không thể từ chối phiếu kiểm kê');
    }
  };

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16, flexWrap: 'wrap', gap: 8 }}>
        <Title level={4} style={{ margin: 0 }}>Kiểm kê & Điều chỉnh Tồn kho theo Lô</Title>
        <Space wrap>
          <Input.Search
            placeholder="Tìm mã phiếu, kho, lý do..."
            value={search}
            onChange={(e) => { setSearch(e.target.value); if (!e.target.value) { setPage(1); setAppliedSearch(''); } }}
            onSearch={(v) => { setPage(1); setAppliedSearch(v.trim()); }}
            style={{ width: 220 }}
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
              { value: 'Pending', label: 'Chờ duyệt' },
              { value: 'Approved', label: 'Đã duyệt' },
              { value: 'Rejected', label: 'Đã từ chối' },
            ]}
          />
          {hasRole('Admin', 'Warehouse') && (
            <Button type="primary" icon={<PlusOutlined />} onClick={openCreateModal}>Lập phiếu kiểm kê</Button>
          )}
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
                { title: 'Mã vạch', dataIndex: 'barcode', width: 140 },
                { title: 'Tồn hệ thống (lúc lập)', dataIndex: 'systemQuantity', align: 'right' },
                { title: 'Tồn thực tế', dataIndex: 'actualQuantity', align: 'right' },
                {
                  title: 'Chênh lệch',
                  dataIndex: 'difference',
                  align: 'right',
                  render: (v) => <Tag color={v > 0 ? 'green' : v < 0 ? 'red' : 'default'}>{v > 0 ? `+${v}` : v}</Tag>,
                },
              ]}
            />
          ),
        }}
        columns={[
          { title: 'Mã phiếu', dataIndex: 'code', width: 165 },
          { title: 'Ngày kiểm kê', dataIndex: 'adjustmentDate', width: 135, render: (v) => dayjs(v).format('DD/MM/YYYY HH:mm') },
          {
            title: 'Trạng thái',
            dataIndex: 'status',
            width: 110,
            render: (s) => {
              const meta = STATUS_META[s] || { color: 'default', label: s };
              return <Tag color={meta.color}>{meta.label}</Tag>;
            },
          },
          { title: 'Kho', dataIndex: 'warehouseName' },
          {
            title: 'Lý do',
            render: (_, r) => (
              <div style={{ fontSize: 12 }}>
                <div>{r.reason}</div>
                {r.rejectionReason && <div style={{ color: '#cf1322' }}>Từ chối: {r.rejectionReason}</div>}
              </div>
            ),
          },
          {
            title: 'Người lập / Xử lý',
            render: (_, r) => (
              <div style={{ fontSize: 12 }}>
                <div>Lập: {r.createdBy}</div>
                {r.approvedBy && <div style={{ color: '#389e0d' }}>Duyệt: {r.approvedBy}</div>}
                {r.rejectedBy && <div style={{ color: '#cf1322' }}>Từ chối: {r.rejectedBy}</div>}
              </div>
            ),
          },
          ...(hasRole('Admin') ? [{
            title: 'Thao tác',
            width: 140,
            render: (_, r) => r.status === 'Pending' && (
              <Space>
                <Popconfirm title={`Duyệt phiếu kiểm kê ${r.code} và cập nhật tồn kho?`} onConfirm={() => handleApprove(r.id)}>
                  <Button size="small" type="primary" icon={<CheckOutlined />} title="Duyệt phiếu" />
                </Popconfirm>
                <Button size="small" danger icon={<CloseOutlined />} title="Từ chối phiếu" onClick={() => {
                  rejectForm.resetFields();
                  setRejectModal({ open: true, adjustment: r });
                }} />
              </Space>
            ),
          }] : []),
        ]}
      />

      <Modal
        title="Phiếu Kiểm kê & Điều chỉnh theo Lô (Chờ duyệt — chỉ lưu dòng đã nhập tồn thực tế)"
        open={modalOpen}
        onCancel={() => setModalOpen(false)}
        onOk={() => form.submit()}
        width={980}
        okText={`Gửi chờ duyệt (${enteredBatches.length} lô)`}
        cancelText="Hủy"
      >
        <Form form={form} layout="vertical" onFinish={handleCreate}>
          <Space style={{ width: '100%' }} size="middle" wrap>
            <Form.Item name="warehouseId" label="Kho kiểm kê" rules={[{ required: true, message: 'Chọn kho kiểm kê' }]} style={{ width: 250 }}>
              <Select
                {...SEARCHABLE_SELECT_PROPS}
                placeholder="Chọn kho kiểm kê"
                options={warehouses.map((w) => ({ value: w.id, label: w.name }))}
                onChange={(val) => { setSelectedWarehouseId(val); setEntries({}); setTablePage(1); }}
              />
            </Form.Item>
            <Form.Item name="reason" label="Lý do kiểm kê" rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập lý do kiểm kê' }]} style={{ width: 600 }}>
              <Input placeholder="Kiểm kê định kỳ / hao hụt / hư hỏng..." />
            </Form.Item>
          </Space>

          <Divider orientation="left" style={{ margin: '8px 0 12px' }}>Bảng nhập tồn thực tế theo lô</Divider>

          {!selectedWarehouseId ? (
            <Alert type="info" showIcon message="Vui lòng chọn Kho kiểm kê trước để hiển thị danh sách lô hàng." />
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
                    <Switch checked={onlyEntered} onChange={(v) => { setOnlyEntered(v); setTablePage(1); }} />
                    <span>Chỉ xem lô đã nhập ({enteredBatches.length})</span>
                  </Space>
                </Space>
                <Space>
                  <Tag color="blue">Đã nhập kiểm kê: <b>{enteredBatches.length}</b> lô</Tag>
                  {(() => {
                    let plus = 0; let minus = 0;
                    for (const { batch, actual } of enteredBatches) {
                      const d = Number(actual) - Number(batch.remainingQuantity);
                      if (d > 0) plus += d; else if (d < 0) minus += d;
                    }
                    return (
                      <>
                        {plus > 0 && <Tag color="green">Tăng: +{Math.round(plus * 100) / 100}</Tag>}
                        {minus < 0 && <Tag color="red">Giảm: {Math.round(minus * 100) / 100}</Tag>}
                      </>
                    );
                  })()}
                </Space>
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
                  showTotal: (t) => `Tổng ${t} lô trong kho`,
                  onChange: (p, ps) => { setTablePage(p); setTablePageSize(ps); },
                }}
                columns={[
                  { title: 'Sản phẩm', dataIndex: 'productName' },
                  {
                    title: 'Mã lô / Mã vạch',
                    width: 190,
                    render: (_, b) => (
                      <div style={{ fontSize: 12 }}>
                        <div><b>{b.batchCode}</b></div>
                        <div style={{ color: '#666' }}>BC: {b.barcode}</div>
                      </div>
                    ),
                  },
                  { title: 'Tồn hệ thống', dataIndex: 'remainingQuantity', align: 'right', width: 110 },
                  {
                    title: 'Đang giữ chỗ',
                    dataIndex: 'reservedQuantity',
                    align: 'right',
                    width: 105,
                    render: (v) => v > 0 ? <Tag color="orange">{v}</Tag> : 0,
                  },
                  {
                    title: 'Tồn thực tế',
                    width: 150,
                    render: (_, b) => {
                      const val = entries[b.id];
                      const invalidReserved = isEntered(val) && Number(val) < Number(b.reservedQuantity || 0);
                      return (
                        <div>
                          <InputNumber
                            size="small"
                            min={0}
                            status={invalidReserved ? 'error' : undefined}
                            style={{ width: '100%' }}
                            placeholder="Bỏ trống nếu không kiểm"
                            value={isEntered(val) ? val : null}
                            onChange={(v) => setEntries((prev) => ({ ...prev, [b.id]: v }))}
                          />
                          {invalidReserved && (
                            <div style={{ color: '#cf1322', fontSize: 11 }}>Không nhỏ hơn giữ chỗ ({b.reservedQuantity})</div>
                          )}
                        </div>
                      );
                    },
                  },
                  {
                    title: 'Chênh lệch',
                    align: 'right',
                    width: 105,
                    render: (_, b) => {
                      const val = entries[b.id];
                      if (!isEntered(val)) return '—';
                      const diff = Number(val) - Number(b.remainingQuantity);
                      return <Tag color={diff > 0 ? 'green' : diff < 0 ? 'red' : 'default'}>{diff > 0 ? `+${diff}` : diff}</Tag>;
                    },
                  },
                ]}
              />
            </div>
          )}
        </Form>
      </Modal>

      <Modal
        title={`Từ chối phiếu kiểm kê ${rejectModal.adjustment?.code || ''}`}
        open={rejectModal.open}
        onCancel={() => setRejectModal({ open: false, adjustment: null })}
        onOk={() => rejectForm.submit()}
        okText="Xác nhận từ chối"
        okButtonProps={{ danger: true }}
        cancelText="Đóng"
      >
        <Form form={rejectForm} layout="vertical" onFinish={handleReject}>
          <Form.Item name="reason" label="Lý do từ chối" rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập lý do từ chối' }]}>
            <Input.TextArea rows={3} placeholder="Nhập lý do từ chối..." />
          </Form.Item>
        </Form>
      </Modal>
    </div>
  );
}
