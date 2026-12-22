import { useEffect, useState } from 'react';
import { Button, Modal, Popconfirm, Space, Table, message } from 'antd';
import dayjs from 'dayjs';
import client from '../api/client';
import { useAuth } from '../context/AuthContext';

export default function PendingVouchers({ kind, products, warehouses, partners, refreshKey, onChanged }) {
  const { hasRole } = useAuth();
  const [rows, setRows] = useState([]);
  const [selected, setSelected] = useState(null);
  const load = async () => {
    try { setRows((await client.get('/voucherdrafts', { params: { kind } })).data); }
    catch { message.error('Không tải được phiếu chờ duyệt.'); }
  };
  useEffect(() => { load(); }, [kind, refreshKey]);
  const name = (items, id) => items.find(x => x.id === id)?.name || (id ? String(id) : '—');
  const process = async (row, approve) => {
    try {
      const route = kind === 'PN' ? 'stockins' : 'stockouts';
      await client.post(approve ? `/${route}/drafts/${row.id}/approve` : `/voucherdrafts/${row.id}/cancel`);
      message.success(approve ? 'Đã duyệt và cập nhật tồn kho.' : 'Đã hủy phiếu chờ duyệt.');
      setSelected(null);
      await load();
      onChanged?.();
    } catch (e) { message.error(e.response?.data?.message || 'Không xử lý được phiếu.'); }
  };
  return <>
    <h3>Phiếu chờ duyệt</h3>
    <Table rowKey="id" dataSource={rows} size="small" pagination={false} columns={[
      { title: 'Mã phiếu', dataIndex: 'code' },
      { title: 'Ngày lập', dataIndex: 'createdAt', render: v => dayjs(v).format('DD/MM/YYYY HH:mm') },
      { title: 'Người lập', dataIndex: 'createdBy' },
      { title: 'Thao tác', render: (_, r) => <Space>
        <Button onClick={() => setSelected(r)}>Xem chi tiết</Button>
        {hasRole('Admin') && <Popconfirm title="Hủy phiếu chờ duyệt?" onConfirm={() => process(r, false)}><Button danger>Hủy</Button></Popconfirm>}
      </Space> }
    ]} />
    <Modal title={selected?.code} open={!!selected} onCancel={() => setSelected(null)}
      footer={hasRole('Admin') && selected ? <Popconfirm title="Duyệt phiếu và cập nhật tồn kho?" onConfirm={() => process(selected, true)}><Button type="primary">Duyệt phiếu</Button></Popconfirm> : null}>
      {selected && <>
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
  </>;
}
