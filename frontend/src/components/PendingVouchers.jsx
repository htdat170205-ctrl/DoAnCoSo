import { useEffect, useState } from 'react';
import { Button, Form, Input, Modal, Popconfirm, Select, Space, Table, Tag, message } from 'antd';
import dayjs from 'dayjs';
import client from '../api/client';
import { useAuth } from '../context/AuthContext';

const DRAFT_STATUS_META = {
  Pending: { color: 'gold', label: 'Chờ duyệt' },
  Confirmed: { color: 'green', label: 'Đã duyệt' },
  Rejected: { color: 'red', label: 'Đã từ chối' },
  Withdrawn: { color: 'default', label: 'Đã rút' },
  Cancelled: { color: 'default', label: 'Đã hủy' },
};

export default function PendingVouchers({ kind, products, warehouses, partners, refreshKey, onChanged }) {
  const { user, hasRole } = useAuth();
  const [rows, setRows] = useState([]);
  const [statusFilter, setStatusFilter] = useState(undefined);
  const [selected, setSelected] = useState(null);
  const [actionModal, setActionModal] = useState({ open: false, mode: 'reject', row: null });
  const [actionForm] = Form.useForm();

  const load = async () => {
    try {
      const { data } = await client.get('/voucherdrafts', {
        params: { kind, includeHistory: true, status: statusFilter || undefined },
      });
      setRows(data);
    } catch {
      message.error('Không tải được danh sách phiếu chờ duyệt.');
    }
  };

  useEffect(() => { load(); }, [kind, refreshKey, statusFilter]);

  const name = (items, id) => items.find(x => x.id === id)?.name || (id ? String(id) : '—');

  const approveDraft = async (row) => {
    try {
      const route = kind === 'PN' ? 'stockins' : 'stockouts';
      await client.post(`/${route}/drafts/${row.id}/approve`);
      message.success('Đã duyệt và cập nhật tồn kho.');
      setSelected(null);
      await load();
      onChanged?.();
    } catch (e) {
      message.error(e.response?.data?.message || 'Không duyệt được phiếu.');
    }
  };

  const openActionModal = (mode, row) => {
    actionForm.resetFields();
    setActionModal({ open: true, mode, row });
  };

  const submitAction = async (values) => {
    const { mode, row } = actionModal;
    try {
      const url = mode === 'reject'
        ? `/voucherdrafts/${row.id}/reject`
        : `/voucherdrafts/${row.id}/withdraw`;
      const { data } = await client.post(url, { reason: values.reason || '' });
      message.success(data.message || (mode === 'reject' ? 'Đã từ chối phiếu.' : 'Đã rút phiếu.'));
      setActionModal({ open: false, mode: 'reject', row: null });
      setSelected(null);
      actionForm.resetFields();
      await load();
      onChanged?.();
    } catch (e) {
      message.error(e.response?.data?.message || 'Không xử lý được phiếu.');
    }
  };

  return <>
    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 8, flexWrap: 'wrap', gap: 8 }}>
      <h3 style={{ margin: 0 }}>Phiếu chờ duyệt &amp; Lịch sử từ chối / rút</h3>
      <Select
        placeholder="Tất cả chưa duyệt"
        allowClear
        size="small"
        style={{ width: 170 }}
        value={statusFilter}
        onChange={setStatusFilter}
        options={[
          { value: 'Pending', label: 'Chờ duyệt' },
          { value: 'Rejected', label: 'Đã từ chối' },
          { value: 'Withdrawn', label: 'Đã rút' },
          { value: 'Cancelled', label: 'Đã hủy' },
        ]}
      />
    </div>
    <Table rowKey="id" dataSource={rows} size="small" pagination={false} columns={[
      { title: 'Mã phiếu', dataIndex: 'code', width: 185 },
      { title: 'Ngày lập', dataIndex: 'createdAt', width: 135, render: v => dayjs(v).format('DD/MM/YYYY HH:mm') },
      { title: 'Người lập', dataIndex: 'createdBy', width: 150 },
      {
        title: 'Trạng thái',
        dataIndex: 'status',
        width: 110,
        render: s => {
          const meta = DRAFT_STATUS_META[s] || { color: 'default', label: s };
          return <Tag color={meta.color}>{meta.label}</Tag>;
        },
      },
      {
        title: 'Lý do / Xử lý',
        render: (_, r) => r.reason ? (
          <div style={{ fontSize: 12 }}>
            <span style={{ color: r.status === 'Rejected' ? '#cf1322' : '#595959' }}>{r.reason}</span>
            {r.processedBy && <span style={{ color: '#8c8c8c' }}> ({r.processedBy})</span>}
          </div>
        ) : '—',
      },
      {
        title: 'Thao tác',
        width: 240,
        render: (_, r) => <Space size={4} wrap>
          <Button size="small" onClick={() => setSelected(r)}>Xem chi tiết</Button>
          {r.status === 'Pending' && user?.id === r.createdByUserId && (
            <Button size="small" onClick={() => openActionModal('withdraw', r)}>Rút phiếu</Button>
          )}
          {r.status === 'Pending' && hasRole('Admin') && (
            <Button size="small" danger onClick={() => openActionModal('reject', r)}>Từ chối</Button>
          )}
        </Space>,
      },
    ]} />

    <Modal title={selected?.code} open={!!selected} onCancel={() => setSelected(null)}
      footer={selected?.status === 'Pending' ? (
        <Space>
          {user?.id === selected.createdByUserId && (
            <Button onClick={() => openActionModal('withdraw', selected)}>Rút phiếu</Button>
          )}
          {hasRole('Admin') && (
            <>
              <Button danger onClick={() => openActionModal('reject', selected)}>Từ chối</Button>
              <Popconfirm title="Duyệt phiếu và cập nhật tồn kho?" onConfirm={() => approveDraft(selected)}>
                <Button type="primary">Duyệt phiếu</Button>
              </Popconfirm>
            </>
          )}
        </Space>
      ) : null}>
      {selected && <>
        <p>Trạng thái: <Tag color={(DRAFT_STATUS_META[selected.status] || {}).color}>{(DRAFT_STATUS_META[selected.status] || {}).label || selected.status}</Tag></p>
        {selected.reason && (
          <p style={{ color: selected.status === 'Rejected' ? '#cf1322' : '#595959' }}>
            Lý do: <b>{selected.reason}</b>
            {selected.processedBy ? ` — ${selected.processedBy}` : ''}
            {selected.processedAt ? ` (${dayjs(selected.processedAt).format('DD/MM/YYYY HH:mm')})` : ''}
          </p>
        )}
        <p>Kho: {name(warehouses, selected.request.warehouseId)}</p>
        <p>{kind === 'PN' ? 'Nhà cung cấp' : 'Khách hàng'}: {name(partners, selected.request.supplierId || selected.request.customerId)}</p>
        <Table size="small" pagination={false} rowKey={(_, i) => i} dataSource={selected.request.details || []} columns={[
          { title: 'Sản phẩm / Lô', render: (_, d) => d.productId ? name(products, d.productId) : `Lô #${d.inventoryBatchId}` },
          { title: 'Mã vạch', dataIndex: 'barcode' },
          { title: 'Số lượng', dataIndex: 'quantity' },
          { title: 'Đơn giá', render: (_, d) => d.importPrice ?? d.unitPrice ?? 'Theo lô' }
        ]} />
        <p>Thanh toán ngay: {selected.request.paidAmount || 0}</p>
        <p>Ghi chú: {selected.request.note || '—'}</p>
      </>}
    </Modal>

    <Modal
      title={actionModal.mode === 'reject'
        ? `Từ chối phiếu ${actionModal.row?.code || ''}`
        : `Rút phiếu chờ duyệt ${actionModal.row?.code || ''}`}
      open={actionModal.open}
      onCancel={() => setActionModal({ open: false, mode: 'reject', row: null })}
      onOk={() => actionForm.submit()}
      okText={actionModal.mode === 'reject' ? 'Xác nhận từ chối' : 'Xác nhận rút phiếu'}
      okButtonProps={{ danger: actionModal.mode === 'reject' }}
      cancelText="Đóng"
    >
      <Form form={actionForm} layout="vertical" onFinish={submitAction}>
        <Form.Item
          name="reason"
          label={actionModal.mode === 'reject' ? 'Lý do từ chối (bắt buộc)' : 'Lý do rút phiếu (tùy chọn)'}
          rules={actionModal.mode === 'reject' ? [{ required: true, whitespace: true, message: 'Vui lòng nhập lý do từ chối' }] : []}
        >
          <Input.TextArea rows={3} placeholder={actionModal.mode === 'reject' ? 'Nhập lý do từ chối...' : 'Nhập lý do rút phiếu (nếu có)...'} />
        </Form.Item>
      </Form>
    </Modal>
  </>;
}
