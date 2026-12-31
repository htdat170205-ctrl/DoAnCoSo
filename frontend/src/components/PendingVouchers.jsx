import { useEffect, useState } from 'react';
import { Alert, Button, Form, Input, Modal, Popconfirm, Select, Space, Table, Tag, Tooltip, message } from 'antd';
import dayjs from 'dayjs';
import client, { formatCurrency } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { SEARCHABLE_SELECT_PROPS } from '../utils/search';

const DRAFT_STATUS_META = {
  Pending: { color: 'gold', label: 'Chờ duyệt' },
  Confirmed: { color: 'green', label: 'Đã duyệt' },
  Rejected: { color: 'red', label: 'Đã từ chối' },
  Withdrawn: { color: 'default', label: 'Đã rút' },
  Cancelled: { color: 'default', label: 'Đã hủy' },
};

const EXPORT_MODE_LABEL = {
  FEFO: 'FEFO (Hết hạn trước)',
  FIFO: 'FIFO (Nhập trước)',
  MANUAL: 'Chọn lô đích danh',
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
        {...SEARCHABLE_SELECT_PROPS}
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
      { title: 'Người lập', dataIndex: 'createdBy', width: 140 },
      {
        title: 'Trạng thái',
        dataIndex: 'status',
        width: 110,
        render: s => {
          const meta = DRAFT_STATUS_META[s] || { color: 'default', label: s };
          return <Tag color={meta.color}>{meta.label}</Tag>;
        },
      },
      ...(kind === 'PX' ? [{
        title: 'Dự kiến xuất theo lô',
        render: (_, r) => {
          if (r.status !== 'Pending') return '—';
          const items = r.plannedAllocations || [];
          return (
            <Space size={4} wrap>
              {r.allocationWarning && <Tag color="red">{r.allocationWarning}</Tag>}
              {r.pendingConflictWarning && (
                <Tooltip title={r.pendingConflictWarning}>
                  <Tag color="orange">⚠ Tranh chấp tồn chờ duyệt</Tag>
                </Tooltip>
              )}
              {items.length > 0 ? items.map((a, i) => (
                <Tag key={i} color="geekblue">
                  {a.productName} | {a.batchCode} (SL: {a.quantity}{a.expiryDate ? `, HSD: ${dayjs(a.expiryDate).format('DD/MM/YY')}` : ''})
                </Tag>
              )) : (!r.allocationWarning && '—')}
            </Space>
          );
        },
      }] : []),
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
        width: 285,
        render: (_, r) => <Space size={4} wrap>
          <Button size="small" type="primary" ghost onClick={() => setSelected(r)}>Xem chi tiết</Button>
          {r.status === 'Pending' && hasRole('Admin') && (
            <Popconfirm title={`Duyệt phiếu ${r.code} và cập nhật tồn kho?`} onConfirm={() => approveDraft(r)}>
              <Button size="small" type="primary">Duyệt</Button>
            </Popconfirm>
          )}
          {r.status === 'Pending' && user?.id === r.createdByUserId && (
            <Button size="small" onClick={() => openActionModal('withdraw', r)}>Rút phiếu</Button>
          )}
          {r.status === 'Pending' && hasRole('Admin') && (
            <Button size="small" danger onClick={() => openActionModal('reject', r)}>Từ chối</Button>
          )}
        </Space>,
      },
    ]} />

    <Modal title={`Chi tiết phiếu ${selected?.code || ''}`} open={!!selected} onCancel={() => setSelected(null)} width={920}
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
        <Space wrap size="large" style={{ marginBottom: 12 }}>
          <span>Trạng thái: <Tag color={(DRAFT_STATUS_META[selected.status] || {}).color}>{(DRAFT_STATUS_META[selected.status] || {}).label || selected.status}</Tag></span>
          <span>Kho: <b>{name(warehouses, selected.request.warehouseId)}</b></span>
          <span>{kind === 'PN' ? 'Nhà cung cấp' : 'Khách hàng'}: <b>{name(partners, selected.request.supplierId || selected.request.customerId)}</b></span>
          {kind === 'PX' && selected.request.exportMode && (
            <span>Phương thức: <Tag color="blue">{EXPORT_MODE_LABEL[selected.request.exportMode] || selected.request.exportMode}</Tag></span>
          )}
        </Space>
        {selected.reason && (
          <Alert
            type={selected.status === 'Rejected' ? 'error' : 'info'}
            style={{ marginBottom: 12 }}
            message={`Lý do: ${selected.reason}${selected.processedBy ? ` — ${selected.processedBy}` : ''}${selected.processedAt ? ` (${dayjs(selected.processedAt).format('DD/MM/YYYY HH:mm')})` : ''}`}
          />
        )}
        {kind === 'PX' && selected.status === 'Pending' && selected.allocationWarning && (
          <Alert
            type="error"
            showIcon
            style={{ marginBottom: 12 }}
            message="Cảnh báo tồn kho dự kiến khi duyệt"
            description={selected.allocationWarning}
          />
        )}
        {kind === 'PX' && selected.status === 'Pending' && selected.pendingConflictWarning && (
          <Alert
            type="warning"
            showIcon
            style={{ marginBottom: 12 }}
            message="Cảnh báo tranh chấp giữa nhiều phiếu chờ duyệt"
            description={selected.pendingConflictWarning}
          />
        )}
        {kind === 'PX' && selected.status === 'Pending' && selected.plannedAllocations?.length > 0 ? (
          <>
            <div style={{ fontWeight: 600, marginBottom: 6 }}>Lô hàng dự kiến xuất khi duyệt:</div>
            <Table
              size="small"
              pagination={false}
              rowKey={(_, i) => i}
              dataSource={selected.plannedAllocations}
              columns={[
                { title: 'SKU', dataIndex: 'productSku', width: 85 },
                { title: 'Sản phẩm', dataIndex: 'productName' },
                { title: 'Mã lô', dataIndex: 'batchCode', width: 155 },
                { title: 'Mã vạch', dataIndex: 'barcode', width: 135 },
                { title: 'Ngày SX', dataIndex: 'manufactureDate', width: 100, render: (v) => v ? dayjs(v).format('DD/MM/YYYY') : '—' },
                { title: 'Hạn SD', dataIndex: 'expiryDate', width: 100, render: (v) => v ? dayjs(v).format('DD/MM/YYYY') : '—' },
                { title: 'SL xuất', dataIndex: 'quantity', align: 'right', width: 80, render: (v) => <b>{v}</b> },
                { title: 'Đơn giá', dataIndex: 'unitPrice', align: 'right', width: 110, render: formatCurrency },
              ]}
            />
          </>
        ) : (
          <Table size="small" pagination={false} rowKey={(_, i) => i} dataSource={selected.request.details || []} columns={[
            { title: 'Sản phẩm / Lô', render: (_, d) => d.productId ? name(products, d.productId) : `Lô #${d.inventoryBatchId}` },
            ...(kind === 'PN' ? [
              { title: 'Mã vạch', dataIndex: 'barcode' },
              { title: 'Ngày SX', dataIndex: 'manufactureDate', render: (v) => v ? dayjs(v).format('DD/MM/YYYY') : '—' },
              { title: 'Hạn SD', dataIndex: 'expiryDate', render: (v) => v ? dayjs(v).format('DD/MM/YYYY') : '—' },
            ] : []),
            { title: 'Số lượng', dataIndex: 'quantity', align: 'right' },
            { title: 'Đơn giá', align: 'right', render: (_, d) => {
              const price = d.importPrice ?? d.unitPrice;
              return price !== undefined && price !== null ? formatCurrency(price) : 'Theo lô';
            } },
          ]} />
        )}
        <div style={{ marginTop: 12 }}>
          <p style={{ marginBottom: 4 }}>Thanh toán ngay: <b>{formatCurrency(selected.request.paidAmount || 0)}</b></p>
          <p style={{ marginBottom: 0 }}>Ghi chú: {selected.request.note || '—'}</p>
        </div>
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
