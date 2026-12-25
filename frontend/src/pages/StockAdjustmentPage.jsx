import { useEffect, useState } from 'react';
import { Table, Button, Modal, Form, Select, InputNumber, Input, Space, Tag, Popconfirm, message, Typography } from 'antd';
import { PlusOutlined, DeleteOutlined, CheckOutlined, CloseOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination } from '../api/client';
import { useAuth } from '../context/AuthContext';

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

  const warehouseBatches = batches.filter((b) => !selectedWarehouseId || b.warehouseId === selectedWarehouseId);

  const handleCreate = async (values) => {
    try {
      await client.post('/stockadjustments', values);
      message.success('Đã lập phiếu kiểm kê chờ duyệt!');
      setModalOpen(false);
      form.resetFields();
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
            <Button type="primary" icon={<PlusOutlined />} onClick={() => {
              setSelectedWarehouseId(null);
              form.setFieldsValue({ details: [{ actualQuantity: 0 }] });
              setModalOpen(true);
            }}>Lập phiếu kiểm kê</Button>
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

      <Modal title="Phiếu Kiểm kê & Điều chỉnh theo Lô (Chờ duyệt)" open={modalOpen} onCancel={() => setModalOpen(false)} onOk={() => form.submit()} width={760} okText="Gửi chờ duyệt" cancelText="Hủy">
        <Form form={form} layout="vertical" onFinish={handleCreate}>
          <Space style={{ width: '100%' }} size="middle">
            <Form.Item name="warehouseId" label="Kho kiểm kê" rules={[{ required: true, message: 'Chọn kho kiểm kê' }]} style={{ width: 240 }}>
              <Select options={warehouses.map((w) => ({ value: w.id, label: w.name }))} onChange={setSelectedWarehouseId} />
            </Form.Item>
            <Form.Item name="reason" label="Lý do kiểm kê" rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập lý do kiểm kê' }]} style={{ width: 440 }}>
              <Input placeholder="Kiểm kê định kỳ / hao hụt / hư hỏng..." />
            </Form.Item>
          </Space>

          <Form.List name="details">
            {(fields, { add, remove }) => (
              <>
                {fields.map(({ key, name, ...restField }) => (
                  <Space key={key} style={{ display: 'flex', marginBottom: 8 }} align="baseline">
                    <Form.Item {...restField} name={[name, 'inventoryBatchId']} rules={[{ required: true, message: 'Chọn lô hàng' }]} style={{ width: 460 }}>
                      <Select
                        showSearch
                        optionFilterProp="label"
                        placeholder={selectedWarehouseId ? 'Chọn lô hàng' : 'Chọn kho trước'}
                        disabled={!selectedWarehouseId}
                        options={warehouseBatches.map((b) => ({
                          value: b.id,
                          label: `${b.productName} | Lô: ${b.batchCode} | Tồn HT: ${b.remainingQuantity}`,
                        }))}
                      />
                    </Form.Item>
                    <Form.Item {...restField} name={[name, 'actualQuantity']} rules={[{ required: true, message: 'Nhập SL thực tế' }]}>
                      <InputNumber min={0} placeholder="SL thực tế" style={{ width: 150 }} />
                    </Form.Item>
                    {fields.length > 1 && <Button danger icon={<DeleteOutlined />} onClick={() => remove(name)} />}
                  </Space>
                ))}
                <Button type="dashed" onClick={() => add({ actualQuantity: 0 })} block icon={<PlusOutlined />}>Thêm lô kiểm kê</Button>
              </>
            )}
          </Form.List>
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
