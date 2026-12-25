import { useEffect, useState } from 'react';
import { Table, Button, Modal, Form, Select, InputNumber, Input, Space, Tag, Popconfirm, message, Typography, Divider } from 'antd';
import { PlusOutlined, DeleteOutlined, SwapOutlined, CheckOutlined, StopOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination } from '../api/client';
import { useAuth } from '../context/AuthContext';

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

  const srcBatches = batches.filter((b) => !sourceWarehouseId || b.warehouseId === sourceWarehouseId);

  const handleCreate = async (values) => {
    try {
      await client.post('/stocktransfers', values);
      message.success('Đã lập phiếu chuyển kho (Đang chuyển) và trừ tồn kho nguồn!');
      setModalOpen(false);
      form.resetFields();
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
            <Button type="primary" icon={<PlusOutlined />} onClick={() => {
              setSourceWarehouseId(null);
              form.setFieldsValue({ details: [{ quantity: 1 }] });
              setModalOpen(true);
            }}>Lập phiếu chuyển kho</Button>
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

      <Modal title="Lập Phiếu Chuyển Kho Nội Bộ" open={modalOpen} onCancel={() => setModalOpen(false)} onOk={() => form.submit()} width={760} okText="Xuất chuyển kho" cancelText="Hủy">
        <div style={{ marginBottom: 12, color: '#8c8c8c', fontSize: 12 }}>
          Ngày chuyển kho tự động lấy theo giờ máy chủ. Khi tạo phiếu, tồn kho nguồn sẽ giảm và chuyển sang trạng thái Đang chuyển cho đến khi kho đích xác nhận nhận hàng.
        </div>
        <Form form={form} layout="vertical" onFinish={handleCreate}>
          <Space style={{ width: '100%' }} size="middle" wrap>
            <Form.Item name="sourceWarehouseId" label="Kho xuất đi" rules={[{ required: true }]} style={{ width: 230 }}>
              <Select options={warehouses.map((w) => ({ value: w.id, label: w.name }))} onChange={setSourceWarehouseId} />
            </Form.Item>
            <Form.Item name="destinationWarehouseId" label="Kho nhận đến" rules={[{ required: true }]} style={{ width: 230 }}>
              <Select options={warehouses.map((w) => ({ value: w.id, label: w.name }))} />
            </Form.Item>
            <Form.Item name="note" label="Ghi chú" style={{ width: 220 }}>
              <Input />
            </Form.Item>
          </Space>

          <Divider orientation="left">Danh sách lô hàng chuyển</Divider>
          <Form.List name="details">
            {(fields, { add, remove }) => (
              <>
                {fields.map(({ key, name, ...restField }) => (
                  <Space key={key} style={{ display: 'flex', marginBottom: 8 }} align="baseline">
                    <Form.Item {...restField} name={[name, 'inventoryBatchId']} rules={[{ required: true, message: 'Chọn lô hàng' }]} style={{ width: 480 }}>
                      <Select
                        showSearch
                        optionFilterProp="label"
                        placeholder={sourceWarehouseId ? 'Chọn lô hàng / mã vạch' : 'Chọn kho xuất trước'}
                        disabled={!sourceWarehouseId}
                        options={srcBatches.map((b) => ({
                          value: b.id,
                          label: `${b.productName} | Lô: ${b.batchCode} | BC: ${b.barcode} | Tồn: ${b.remainingQuantity}`,
                        }))}
                      />
                    </Form.Item>
                    <Form.Item {...restField} name={[name, 'quantity']} rules={[{ required: true }]}>
                      <InputNumber min={1} placeholder="SL chuyển" style={{ width: 120 }} />
                    </Form.Item>
                    {fields.length > 1 && <Button danger icon={<DeleteOutlined />} onClick={() => remove(name)} />}
                  </Space>
                ))}
                <Button type="dashed" onClick={() => add({ quantity: 1 })} block icon={<PlusOutlined />}>Thêm lô hàng</Button>
              </>
            )}
          </Form.List>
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
