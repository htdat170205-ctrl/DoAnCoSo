import UnitSelector, { convertLines } from '../components/UnitSelector';
import PendingVouchers from '../components/PendingVouchers';
import { useEffect, useState } from 'react';
import { Table, Button, Modal, Form, Select, InputNumber, DatePicker, Input, Space, Tag, Popconfirm, message, Typography, Divider } from 'antd';
import { PlusOutlined, DeleteOutlined, PrinterOutlined, StopOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination, formatCurrency } from '../api/client';
import { useAuth } from '../context/AuthContext';

const { Title } = Typography;

export default function StockInPage() {
  const { hasRole } = useAuth();
  const canCreate = hasRole('Admin', 'Warehouse');
  const canCancel = hasRole('Admin');
  const canRecordPayment = hasRole('Admin');
  const [draftVersion, setDraftVersion] = useState(0);
  const [list, setList] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(DEFAULT_PAGE_SIZE);
  const [search, setSearch] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');
  const [warehouses, setWarehouses] = useState([]);
  const [suppliers, setSuppliers] = useState([]);
  const [orders, setOrders] = useState([]);
  const [products, setProducts] = useState([]);
  const [conversions, setConversions] = useState([]);
  const [modalOpen, setModalOpen] = useState(false);
  const [form] = Form.useForm();
  const detailValues = Form.useWatch('details', { form, preserve: true }) || [];

  const loadOptions = async () => {
    const [wRes, sRes, pRes, convRes, orderRes] = await Promise.all([
      client.get('/warehouses/options'),
      client.get('/suppliers/options'),
      client.get('/products/options'),
      client.get('/purchaseorders/conversions'),
      client.get('/purchaseorders/options'),
    ]);
    setWarehouses(wRes.data);
    setSuppliers(sRes.data);
    setProducts(pRes.data);
    setConversions(convRes.data);
    setOrders(orderRes.data);
  };

  const loadList = async () => {
    const { data } = await client.get('/stockins', {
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

  const handleCreate = async (values) => {
    try {
      const payload = {
        purchaseOrderId: values.purchaseOrderId || null,
        warehouseId: values.warehouseId,
        supplierId: values.supplierId,
        importDate: values.importDate ? values.importDate.toISOString() : null,
        dueDate: values.dueDate ? values.dueDate.toISOString() : null,
        paidAmount: values.paidAmount || 0,
        note: values.note,
        details: convertLines(values.details, d => d.productId, conversions, ['importPrice', 'salePrice']).map((d) => ({
          ...d,
          expiryDate: d.expiryDate ? d.expiryDate.toISOString() : null,
        })),
      };
      await client.post('/stockins', payload);
      message.success('Đã lưu phiếu nhập chờ duyệt.');
      setDraftVersion(v => v + 1);
      setModalOpen(false);
      form.resetFields();
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || err.message || 'Lỗi tạo phiếu nhập');
    }
  };

  const handleCancelVoucher = async (id) => {
    try {
      const { data } = await client.post(`/stockins/${id}/cancel`);
      message.success(data.message);
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Không thể hủy phiếu');
    }
  };

  const handlePrintPdf = async (id, code) => {
    try {
      const res = await client.get(`/stockins/${id}/pdf`, { responseType: 'blob' });
      const href = URL.createObjectURL(res.data);
      const a = document.createElement('a');
      a.href = href;
      a.download = `${code}.pdf`;
      a.click();
      URL.revokeObjectURL(href);
    } catch {
      message.error('Lỗi tải PDF');
    }
  };

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16, flexWrap: 'wrap', gap: 8 }}>
        <Title level={4} style={{ margin: 0 }}>Phiếu Nhập Kho (Theo Lô, Mã vạch & Giá lô)</Title>
        <Space>
          <Input.Search
            placeholder="Tìm mã phiếu, NCC..."
            value={search}
            onChange={(e) => { setSearch(e.target.value); if (!e.target.value) { setPage(1); setAppliedSearch(''); } }}
            onSearch={(v) => { setPage(1); setAppliedSearch(v.trim()); }}
            style={{ width: 220 }}
            allowClear
          />
          {canCreate && (
            <Button type="primary" icon={<PlusOutlined />} onClick={() => {
              form.setFieldsValue({ importDate: dayjs(), paidAmount: 0, details: [{ quantity: 1, importPrice: 0, salePrice: 0 }] });
              setModalOpen(true);
            }}>Tạo phiếu nhập</Button>
          )}
        </Space>
      </div>

      <PendingVouchers kind="PN" products={products} warehouses={warehouses} partners={suppliers}
        refreshKey={draftVersion} onChanged={loadData} />
      <h3>Phiếu đã duyệt và đã hủy</h3>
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
                { title: 'Mã lô', dataIndex: 'batchCode', width: 160 },
                { title: 'Mã vạch', dataIndex: 'barcode', width: 150 },
                { title: 'SL', dataIndex: 'quantity', align: 'right' },
                { title: 'Giá nhập', dataIndex: 'importPrice', align: 'right', render: formatCurrency },
                { title: 'Giá bán lô', dataIndex: 'salePrice', align: 'right', render: formatCurrency },
                { title: 'Thành tiền', dataIndex: 'totalPrice', align: 'right', render: formatCurrency },
              ]}
            />
          ),
        }}
        columns={[
          { title: 'Mã phiếu', dataIndex: 'code', width: 170 },
          { title: 'Ngày nhập', dataIndex: 'importDate', render: (v) => dayjs(v).format('DD/MM/YYYY HH:mm') },
          { title: 'Kho nhập', dataIndex: 'warehouseName' },
          { title: 'Nhà cung cấp', dataIndex: 'supplierName' },
          { title: 'Tổng tiền', dataIndex: 'totalAmount', align: 'right', render: formatCurrency },
          {
            title: 'Trạng thái',
            dataIndex: 'status',
            render: (s) => <Tag color={s === 'Cancelled' ? 'default' : 'green'}>{s === 'Cancelled' ? 'Đã hủy' : 'Đã duyệt'}</Tag>,
          },
          {
            title: 'Còn nợ',
            dataIndex: 'remainingDebt',
            align: 'right',
            render: (v, r) => (
              <Tag color={r.isOverdue ? 'red' : v > 0 ? 'orange' : 'green'}>
                {formatCurrency(v)} {r.isOverdue ? '(Quá hạn)' : ''}
              </Tag>
            ),
          },
          {
            title: 'Thao tác',
            width: 120,
            render: (_, r) => (
              <Space>
                <Button size="small" icon={<PrinterOutlined />} title="In phiếu PDF" onClick={() => handlePrintPdf(r.id, r.code)} />
                {canCancel && r.status !== 'Cancelled' && (
                  <Popconfirm title="Hủy phiếu nhập này và hoàn tồn kho?" onConfirm={() => handleCancelVoucher(r.id)}>
                    <Button size="small" danger icon={<StopOutlined />} title="Hủy phiếu" />
                  </Popconfirm>
                )}
              </Space>
            ),
          },
        ]}
      />

      <Modal title="Lập Phiếu Nhập Kho (Mỗi dòng tạo 1 Lô hàng)" open={modalOpen} onCancel={() => setModalOpen(false)} onOk={() => form.submit()} width={960} okText="Lưu phiếu nhập" cancelText="Hủy">
        <Form form={form} layout="vertical" onFinish={handleCreate}>
          <Form.Item name="purchaseOrderId" label="Đơn mua hàng (tùy chọn)">
            <Select allowClear placeholder="Chọn đơn để nhập theo số lượng còn lại" options={orders.map(o => ({ value: o.id, label: `${o.code} - ${o.supplierName}` }))}
              onChange={id => {
                const o = orders.find(x => x.id === id);
                if (!o) return;
                form.setFieldsValue({ warehouseId: o.warehouseId, supplierId: o.supplierId,
                  details: o.lines.map(l => ({ productId: l.productId, quantity: l.quantity * l.factor - l.receivedBaseQuantity,
                    importPrice: l.unitPrice / l.factor, salePrice: 0 })).filter(l => l.quantity > 0) });
              }} />
          </Form.Item>
          <Space style={{ width: '100%' }} size="middle" wrap>
            <Form.Item name="warehouseId" label="Kho nhập" rules={[{ required: true }]} style={{ width: 220 }}>
              <Select options={warehouses.map((w) => ({ value: w.id, label: w.name }))} />
            </Form.Item>
            <Form.Item name="supplierId" label="Nhà cung cấp" rules={[{ required: true }]} style={{ width: 280 }}>
              <Select options={suppliers.map((s) => ({ value: s.id, label: s.name }))} />
            </Form.Item>
            <Form.Item name="importDate" label="Ngày nhập" style={{ width: 200 }}>
              <DatePicker showTime style={{ width: '100%' }} />
            </Form.Item>
          </Space>

          <Divider orientation="left">Chi tiết lô hàng nhập</Divider>
          <Form.List name="details">
            {(fields, { add, remove }) => (
              <>
                {fields.map(({ key, name, ...restField }) => (
                  <Space key={key} style={{ display: 'flex', marginBottom: 8, flexWrap: 'wrap' }} align="baseline">
                    <Form.Item {...restField} name={[name, 'productId']} rules={[{ required: true, message: 'Chọn SP' }]} style={{ width: 230 }}>
                      <Select
                        placeholder="Chọn sản phẩm"
                        onChange={() => form.setFieldValue(['details', name, 'inputUnitId'], undefined)}
                        options={products.map((p) => ({ value: p.id, label: `${p.sku} - ${p.name}` }))}
                      />
                    </Form.Item>
                    <Form.Item {...restField} name={[name, 'barcode']} rules={[{ required: true, message: 'Nhập mã vạch' }]} style={{ width: 150 }}>
                      <Input placeholder="Mã vạch lô" />
                    </Form.Item>
                    <Form.Item {...restField} name={[name, 'inputUnitId']} hidden><Input /></Form.Item>
                    <UnitSelector form={form} index={name} productId={detailValues[name]?.productId}
                      products={products} conversions={conversions} priceFields={['importPrice', 'salePrice']} />
                    <Form.Item {...restField} name={[name, 'quantity']} rules={[{ required: true }]}>
                      <InputNumber min={0.01} placeholder="SL" style={{ width: 80 }} />
                    </Form.Item>
                    <Form.Item {...restField} name={[name, 'importPrice']} rules={[{ required: true }]}>
                      <InputNumber min={0} placeholder="Giá nhập" style={{ width: 120 }} />
                    </Form.Item>
                    <Form.Item {...restField} name={[name, 'salePrice']} rules={[{ required: true }]}>
                      <InputNumber min={0} placeholder="Giá bán" style={{ width: 120 }} />
                    </Form.Item>
                    <Form.Item {...restField} name={[name, 'expiryDate']}>
                      <DatePicker placeholder="Hạn SD" style={{ width: 130 }} />
                    </Form.Item>
                    {fields.length > 1 && <Button danger icon={<DeleteOutlined />} onClick={() => remove(name)} />}
                  </Space>
                ))}
                <Button type="dashed" onClick={() => add({ quantity: 1, importPrice: 0, salePrice: 0 })} block icon={<PlusOutlined />}>
                  Thêm dòng lô hàng
                </Button>
              </>
            )}
          </Form.List>

          <Space style={{ width: '100%', marginTop: 16 }} size="middle" wrap>
            {canRecordPayment && (
              <Form.Item name="paidAmount" label="Thanh toán ngay (VNĐ)">
                <InputNumber min={0} style={{ width: 200 }} />
              </Form.Item>
            )}
            <Form.Item name="dueDate" label="Hạn thanh toán công nợ">
              <DatePicker style={{ width: 200 }} />
            </Form.Item>
            <Form.Item name="note" label="Ghi chú" style={{ width: 320 }}>
              <Input />
            </Form.Item>
          </Space>
        </Form>
      </Modal>
    </div>
  );
}
