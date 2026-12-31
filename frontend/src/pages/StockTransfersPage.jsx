import { useEffect, useMemo, useState } from 'react';
import { Table, Button, Modal, Form, Select, InputNumber, Input, Space, Tag, Popconfirm, Switch, Alert, message, Typography, Divider } from 'antd';
import { PlusOutlined, SwapOutlined, CheckOutlined, StopOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { SEARCHABLE_SELECT_PROPS, matchesSearch, renderRemainingLifeTag, preventTableEnterSubmit } from '../utils/search';

const { Title } = Typography;

const TRANSFER_STATUS_META = {
  InTransit: { color: 'blue', label: 'Đang chuyển' },
  Received: { color: 'green', label: 'Đã nhận' },
  Cancelled: { color: 'default', label: 'Đã hủy' },
};

export default function StockTransfersPage() {
  const { hasRole } = useAuth();
  const canOperate = hasRole('Admin', 'Warehouse');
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
  const [cancelModal, setCancelModal] = useState({ open: false, transfer: null });
  const [sourceWarehouseId, setSourceWarehouseId] = useState(null);
  const [form] = Form.useForm();
  const [cancelForm] = Form.useForm();

  // Keyed by batchId so search/paging preserves entered quantities
  const [entries, setEntries] = useState({});
  const [itemSearch, setItemSearch] = useState('');
  const [onlySelected, setOnlySelected] = useState(false);
  const [tablePage, setTablePage] = useState(1);
  const [tablePageSize, setTablePageSize] = useState(5);

  const loadOptions = async () => {
    const [wRes, bRes] = await Promise.all([
      client.get('/warehouses/options'),
      client.get('/products/batches', { params: { inStockOnly: true } }),
    ]);
    setWarehouses(wRes.data);
    setBatches(bRes.data);
  };

  const loadList = async () => {
    const { data } = await client.get('/stocktransfers', {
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

  const srcBatches = useMemo(
    () => batches.filter((b) => sourceWarehouseId && b.warehouseId === sourceWarehouseId && (b.availableQuantity ?? b.remainingQuantity) > 0),
    [batches, sourceWarehouseId],
  );

  const selectedBatches = useMemo(
    () => srcBatches.map((b) => ({ batch: b, qty: entries[b.id] })).filter(({ qty }) => Number(qty) > 0),
    [srcBatches, entries],
  );

  const filteredBatches = useMemo(() => {
    return srcBatches.filter((b) => {
      if (onlySelected && !(Number(entries[b.id]) > 0)) return false;
      if (!itemSearch.trim()) return true;
      return matchesSearch(`${b.productSku || ''} ${b.productName} ${b.batchCode} ${b.barcode}`, itemSearch);
    });
  }, [srcBatches, entries, onlySelected, itemSearch]);

  const openCreateModal = () => {
    setSourceWarehouseId(null);
    setEntries({});
    setItemSearch('');
    setOnlySelected(false);
    setTablePage(1);
    form.resetFields();
    setModalOpen(true);
  };

  const handleCreate = async (values) => {
    try {
      if (selectedBatches.length === 0) {
        message.error('Vui lòng nhập số lượng chuyển (> 0) cho ít nhất 1 lô hàng.');
        return;
      }
      const payload = {
        sourceWarehouseId: values.sourceWarehouseId,
        destinationWarehouseId: values.destinationWarehouseId,
        note: values.note,
        details: selectedBatches.map(({ batch, qty }) => ({
          inventoryBatchId: batch.id,
          quantity: Number(qty),
        })),
      };
      await client.post('/stocktransfers', payload);
      message.success('Đã lập phiếu chuyển kho (Đang chuyển) và trừ tồn kho nguồn!');
      setModalOpen(false);
      form.resetFields();
      setEntries({});
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi chuyển kho');
    }
  };

  const handleReceive = async (id) => {
    try {
      const { data } = await client.post(`/stocktransfers/${id}/receive`);
      message.success(data.message || 'Đã xác nhận nhận hàng!');
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi xác nhận nhận hàng');
    }
  };

  const handleCancel = async (values) => {
    try {
      const { data } = await client.post(`/stocktransfers/${cancelModal.transfer.id}/cancel`, { reason: values.reason });
      message.success(data.message || 'Đã hủy phiếu chuyển kho!');
      setCancelModal({ open: false, transfer: null });
      cancelForm.resetFields();
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi hủy phiếu chuyển kho');
    }
  };

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16, flexWrap: 'wrap', gap: 8 }}>
        <Title level={4} style={{ margin: 0 }}>Chuyển Kho Nội Bộ (Đang chuyển → Đã nhận)</Title>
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
              { value: 'InTransit', label: 'Đang chuyển' },
              { value: 'Received', label: 'Đã nhận' },
              { value: 'Cancelled', label: 'Đã hủy' },
            ]}
          />
          {canOperate && (
            <Button type="primary" icon={<PlusOutlined />} onClick={openCreateModal}>Lập phiếu chuyển kho</Button>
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
                { title: 'Lô nguồn', dataIndex: 'sourceBatchCode', width: 160 },
                { title: 'Lô đích', dataIndex: 'destinationBatchCode', width: 190, render: (v) => v || <Tag>Chưa nhận</Tag> },
                { title: 'Mã vạch', dataIndex: 'barcode', width: 140 },
                { title: 'Số lượng chuyển', dataIndex: 'quantity', align: 'right' },
              ]}
            />
          ),
        }}
        columns={[
          { title: 'Mã phiếu', dataIndex: 'code', width: 165 },
          { title: 'Ngày chuyển', dataIndex: 'transferDate', width: 135, render: (v) => dayjs(v).format('DD/MM/YYYY HH:mm') },
          {
            title: 'Trạng thái',
            dataIndex: 'status',
            width: 120,
            render: (s) => {
              const meta = TRANSFER_STATUS_META[s] || { color: 'default', label: s };
              return <Tag color={meta.color}>{meta.label}</Tag>;
            },
          },
          { title: 'Từ kho', dataIndex: 'sourceWarehouseName' },
          { title: '', width: 36, render: () => <SwapOutlined /> },
          { title: 'Đến kho', dataIndex: 'destinationWarehouseName' },
          {
            title: 'Ghi chú / Lý do hủy',
            render: (_, r) => (
              <div style={{ fontSize: 12 }}>
                {r.note && <div>{r.note}</div>}
                {r.cancellationReason && <div style={{ color: '#cf1322' }}>Lý do hủy: {r.cancellationReason}</div>}
              </div>
            ),
          },
          {
            title: 'Người lập / Xử lý',
            render: (_, r) => (
              <div style={{ fontSize: 12 }}>
                <div>Lập: {r.createdBy}</div>
                {r.receivedBy && <div style={{ color: '#389e0d' }}>Nhận: {r.receivedBy} ({r.receivedAt ? dayjs(r.receivedAt).format('DD/MM HH:mm') : ''})</div>}
                {r.cancelledBy && <div style={{ color: '#595959' }}>Hủy: {r.cancelledBy}</div>}
              </div>
            ),
          },
          ...(canOperate ? [{
            title: 'Thao tác',
            width: 190,
            render: (_, r) => r.status === 'InTransit' && (
              <Space>
                <Popconfirm title={`Xác nhận kho ${r.destinationWarehouseName} đã nhận đủ hàng?`} onConfirm={() => handleReceive(r.id)}>
                  <Button size="small" type="primary" icon={<CheckOutlined />}>Nhận hàng</Button>
                </Popconfirm>
                <Button size="small" danger icon={<StopOutlined />} onClick={() => {
                  cancelForm.resetFields();
                  setCancelModal({ open: true, transfer: r });
                }}>Hủy</Button>
              </Space>
            ),
          }] : []),
        ]}
      />

      <Modal
        title="Lập Phiếu Chuyển Kho Nội Bộ (Nhập SL trực tiếp trên bảng — chỉ lưu dòng SL > 0)"
        open={modalOpen}
        onCancel={() => setModalOpen(false)}
        onOk={() => form.submit()}
        width={960}
        okText={`Xuất chuyển kho (${selectedBatches.length} lô)`}
        cancelText="Hủy"
      >
        <div style={{ marginBottom: 12, color: '#8c8c8c', fontSize: 12 }}>
          Ngày chuyển kho tự động lấy theo giờ máy chủ. Khi tạo phiếu, tồn kho nguồn sẽ giảm và chuyển sang trạng thái Đang chuyển cho đến khi kho đích xác nhận nhận hàng.
        </div>
        <Form form={form} layout="vertical" onFinish={handleCreate}>
          <Space style={{ width: '100%' }} size="middle" wrap>
            <Form.Item name="sourceWarehouseId" label="Kho xuất đi" rules={[{ required: true, message: 'Chọn kho xuất đi' }]} style={{ width: 250 }}>
              <Select
                {...SEARCHABLE_SELECT_PROPS}
                placeholder="Chọn kho xuất đi"
                options={warehouses.map((w) => ({ value: w.id, label: w.name }))}
                onChange={(val) => {
                  setSourceWarehouseId(val);
                  if (form.getFieldValue('destinationWarehouseId') === val) {
                    form.setFieldValue('destinationWarehouseId', undefined);
                  }
                  setEntries({});
                  setTablePage(1);
                }}
              />
            </Form.Item>
            <Form.Item name="destinationWarehouseId" label="Kho nhận đến" rules={[{ required: true, message: 'Chọn kho nhận đến' }]} style={{ width: 250 }}>
              <Select
                {...SEARCHABLE_SELECT_PROPS}
                placeholder="Chọn kho nhận đến"
                options={warehouses.filter((w) => w.id !== sourceWarehouseId).map((w) => ({ value: w.id, label: w.name }))}
              />
            </Form.Item>
            <Form.Item name="note" label="Ghi chú" style={{ width: 340 }}>
              <Input placeholder="Ghi chú phiếu chuyển kho..." />
            </Form.Item>
          </Space>

          <Divider orientation="left" style={{ margin: '8px 0 12px' }}>Danh sách lô hàng tại kho nguồn</Divider>

          {!sourceWarehouseId ? (
            <Alert type="info" showIcon message="Vui lòng chọn Kho xuất đi trước để hiển thị danh sách lô hàng khả dụng." />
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
                    width: 190,
                    render: (_, b) => (
                      <div style={{ fontSize: 12 }}>
                        <div><b>{b.batchCode}</b></div>
                        <div style={{ color: '#666' }}>BC: {b.barcode}</div>
                      </div>
                    ),
                  },
                  {
                    title: 'Hạn SD / Vòng đời',
                    width: 145,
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
                    title: 'Tồn khả dụng',
                    align: 'right',
                    width: 110,
                    render: (_, b) => <Tag color="green">{b.availableQuantity ?? b.remainingQuantity}</Tag>,
                  },
                  {
                    title: 'SL chuyển',
                    width: 120,
                    render: (_, b) => (
                      <InputNumber
                        size="small"
                        min={0}
                        max={b.availableQuantity ?? b.remainingQuantity}
                        style={{ width: '100%' }}
                        placeholder="0"
                        value={entries[b.id] ?? null}
                        onChange={(v) => setEntries((prev) => ({ ...prev, [b.id]: v }))}
                      />
                    ),
                  },
                ]}
              />
            </div>
          )}
        </Form>
      </Modal>

      <Modal
        title={`Hủy phiếu chuyển kho ${cancelModal.transfer?.code || ''}`}
        open={cancelModal.open}
        onCancel={() => setCancelModal({ open: false, transfer: null })}
        onOk={() => cancelForm.submit()}
        okText="Xác nhận hủy & hoàn tồn kho nguồn"
        okButtonProps={{ danger: true }}
        cancelText="Đóng"
      >
        <Form form={cancelForm} layout="vertical" onFinish={handleCancel}>
          <Form.Item name="reason" label="Lý do hủy phiếu chuyển kho" rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập lý do hủy' }]}>
            <Input.TextArea rows={3} placeholder="Nhập lý do hủy bắt buộc..." />
          </Form.Item>
        </Form>
      </Modal>
    </div>
  );
}
