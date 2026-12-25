import { useEffect, useState } from 'react';
import { Table, Button, Modal, Form, Select, InputNumber, DatePicker, Input, Space, Tag, Popconfirm, message, Typography, Divider } from 'antd';
import { PlusOutlined, DeleteOutlined, CheckCircleOutlined, StopOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination, formatCurrency } from '../api/client';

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

  const availBatches = batches.filter((b) => (!selectedWarehouseId || b.warehouseId === selectedWarehouseId) && b.availableQuantity > 0);

  const handleCreate = async (values) => {
    try {
      await client.post('/stockreservations', {
        ...values,
        expiresAt: values.expiresAt ? values.expiresAt.toISOString() : null,
      });
      message.success('Đã tạo đơn đặt hàng & giữ chỗ tồn kho!');
      setModalOpen(false);
      form.resetFields();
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
          <Button type="primary" icon={<PlusOutlined />} onClick={() => {
            setSelectedWarehouseId(null);
            form.setFieldsValue({ expiresAt: dayjs().add(3, 'day'), details: [{ quantity: 1 }] });
            setModalOpen(true);
          }}>Tạo đơn giữ chỗ</Button>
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

      <Modal title="Đặt hàng trước & Giữ chỗ Tồn kho" open={modalOpen} onCancel={() => setModalOpen(false)} onOk={() => form.submit()} width={840} okText="Giữ chỗ ngay" cancelText="Hủy">
        <Form form={form} layout="vertical" onFinish={handleCreate}>
          <Space style={{ width: '100%' }} size="middle" wrap>
            <Form.Item name="warehouseId" label="Kho giữ hàng" rules={[{ required: true }]} style={{ width: 220 }}>
              <Select options={warehouses.map((w) => ({ value: w.id, label: w.name }))} onChange={setSelectedWarehouseId} />
            </Form.Item>
            <Form.Item name="customerId" label="Khách hàng" rules={[{ required: true }]} style={{ width: 280 }}>
              <Select options={customers.map((c) => ({ value: c.id, label: c.name }))} />
            </Form.Item>
            <Form.Item name="expiresAt" label="Hạn giữ chỗ" style={{ width: 190 }}>
              <DatePicker style={{ width: '100%' }} />
            </Form.Item>
          </Space>

          <Divider orientation="left">Chi tiết lô hàng giữ chỗ</Divider>
          <Form.List name="details">
            {(fields, { add, remove }) => (
              <>
                {fields.map(({ key, name, ...restField }) => (
                  <Space key={key} style={{ display: 'flex', marginBottom: 8 }} align="baseline">
                    <Form.Item {...restField} name={[name, 'inventoryBatchId']} rules={[{ required: true }]} style={{ width: 450 }}>
                      <Select
                        showSearch
                        optionFilterProp="label"
                        placeholder={selectedWarehouseId ? 'Chọn lô (hiển thị Tồn khả dụng)' : 'Chọn kho trước'}
                        disabled={!selectedWarehouseId}
                        options={availBatches.map((b) => ({
                          value: b.id,
                          label: `${b.productName} | Lô: ${b.batchCode} | Khả dụng: ${b.availableQuantity} (Giữ: ${b.reservedQuantity})`,
                        }))}
                        onChange={(bid) => {
                          const batch = availBatches.find((b) => b.id === bid);
                          if (batch) {
                            const details = form.getFieldValue('details');
                            details[name].unitPrice = batch.salePrice;
                            form.setFieldsValue({ details });
                          }
                        }}
                      />
                    </Form.Item>
                    <Form.Item {...restField} name={[name, 'quantity']} rules={[{ required: true }]}>
                      <InputNumber min={1} placeholder="SL giữ" style={{ width: 100 }} />
                    </Form.Item>
                    <Form.Item {...restField} name={[name, 'unitPrice']}>
                      <InputNumber min={0} placeholder="Đơn giá" style={{ width: 150 }} />
                    </Form.Item>
                    {fields.length > 1 && <Button danger icon={<DeleteOutlined />} onClick={() => remove(name)} />}
                  </Space>
                ))}
                <Button type="dashed" onClick={() => add({ quantity: 1 })} block icon={<PlusOutlined />}>Thêm lô giữ chỗ</Button>
              </>
            )}
          </Form.List>
          <Form.Item name="note" label="Ghi chú" style={{ marginTop: 12 }}><Input /></Form.Item>
        </Form>
      </Modal>
    </div>
  );
}
