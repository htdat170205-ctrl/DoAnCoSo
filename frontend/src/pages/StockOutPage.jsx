import { useEffect, useState } from 'react';
import { Table, Button, Modal, Form, Select, InputNumber, DatePicker, Input, Space, Tag, Radio, Popconfirm, message, Typography, Divider } from 'antd';
import { PlusOutlined, DeleteOutlined, PrinterOutlined, StopOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import client, { formatCurrency } from '../api/client';

const { Title } = Typography;

export default function StockOutPage() {
  const [list, setList] = useState([]);
  const [warehouses, setWarehouses] = useState([]);
  const [customers, setCustomers] = useState([]);
  const [products, setProducts] = useState([]);
  const [batches, setBatches] = useState([]);
  const [modalOpen, setModalOpen] = useState(false);
  const [selectedWarehouseId, setSelectedWarehouseId] = useState(null);
  const [exportMode, setExportMode] = useState('FEFO');
  const [form] = Form.useForm();

  const loadData = async () => {
    const [soRes, wRes, cRes, pRes, bRes] = await Promise.all([
      client.get('/stockouts'),
      client.get('/warehouses'),
      client.get('/customers'),
      client.get('/products'),
      client.get('/products/batches', { params: { inStockOnly: true } }),
    ]);
    setList(soRes.data);
    setWarehouses(wRes.data);
    setCustomers(cRes.data);
    setProducts(pRes.data);
    setBatches(bRes.data);
  };

  useEffect(() => { loadData(); }, []);

  const warehouseBatches = batches.filter((b) => !selectedWarehouseId || b.warehouseId === selectedWarehouseId);

  const getProductTotalInWarehouse = (pid) =>
    warehouseBatches.filter((b) => b.productId === pid).reduce((sum, b) => sum + b.remainingQuantity, 0);

  const handleCreate = async (values) => {
    try {
      const payload = {
        warehouseId: values.warehouseId,
        customerId: values.customerId,
        exportDate: values.exportDate ? values.exportDate.toISOString() : null,
        dueDate: values.dueDate ? values.dueDate.toISOString() : null,
        paidAmount: values.paidAmount || 0,
        note: values.note,
        exportMode,
        details: values.details,
      };
      await client.post('/stockouts', payload);
      message.success('Tạo phiếu xuất kho thành công!');
      setModalOpen(false);
      form.resetFields();
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi tạo phiếu xuất');
    }
  };

  const handleCancelVoucher = async (id) => {
    try {
      const { data } = await client.post(`/stockouts/${id}/cancel`);
      message.success(data.message);
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Không thể hủy phiếu');
    }
  };

  const handlePrintPdf = async (id, code) => {
    try {
      const res = await client.get(`/stockouts/${id}/pdf`, { responseType: 'blob' });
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
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16 }}>
        <Title level={4} style={{ margin: 0 }}>Phiếu Xuất Kho (FEFO / FIFO / Chọn Lô)</Title>
        <Button type="primary" icon={<PlusOutlined />} onClick={() => {
          setSelectedWarehouseId(null);
          setExportMode('FEFO');
          form.setFieldsValue({ exportDate: dayjs(), paidAmount: 0, details: [{ quantity: 1 }] });
          setModalOpen(true);
        }}>Tạo phiếu xuất</Button>
      </div>

      <Table
        dataSource={list}
        rowKey="id"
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
                { title: 'Số lượng', dataIndex: 'quantity', align: 'right' },
                { title: 'Đơn giá', dataIndex: 'unitPrice', align: 'right', render: formatCurrency },
                { title: 'Thành tiền', dataIndex: 'totalPrice', align: 'right', render: formatCurrency },
              ]}
            />
          ),
        }}
        columns={[
          { title: 'Mã phiếu', dataIndex: 'code', width: 170 },
          { title: 'Ngày xuất', dataIndex: 'exportDate', render: (v) => dayjs(v).format('DD/MM/YYYY HH:mm') },
          { title: 'Kho xuất', dataIndex: 'warehouseName' },
          { title: 'Khách hàng', dataIndex: 'customerName' },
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
                {r.status !== 'Cancelled' && (
                  <Popconfirm title="Hủy phiếu xuất này và hoàn tồn kho?" onConfirm={() => handleCancelVoucher(r.id)}>
                    <Button size="small" danger icon={<StopOutlined />} title="Hủy phiếu" />
                  </Popconfirm>
                )}
              </Space>
            ),
          },
        ]}
      />

      <Modal title="Lập Phiếu Xuất Kho" open={modalOpen} onCancel={() => setModalOpen(false)} onOk={() => form.submit()} width={900} okText="Lưu phiếu xuất" cancelText="Hủy">
        <Form form={form} layout="vertical" onFinish={handleCreate}>
          <Space style={{ width: '100%' }} size="middle" wrap>
            <Form.Item name="warehouseId" label="Kho xuất" rules={[{ required: true }]} style={{ width: 220 }}>
              <Select
                options={warehouses.map((w) => ({ value: w.id, label: w.name }))}
                onChange={(val) => setSelectedWarehouseId(val)}
              />
            </Form.Item>
            <Form.Item name="customerId" label="Khách hàng" rules={[{ required: true }]} style={{ width: 280 }}>
              <Select options={customers.map((c) => ({ value: c.id, label: c.name }))} />
            </Form.Item>
            <Form.Item name="exportDate" label="Ngày xuất" style={{ width: 190 }}>
              <DatePicker showTime style={{ width: '100%' }} />
            </Form.Item>
          </Space>

          <div style={{ marginBottom: 12 }}>
            <span style={{ marginRight: 12, fontWeight: 500 }}>Phương thức xuất lô:</span>
            <Radio.Group value={exportMode} onChange={(e) => {
              setExportMode(e.target.value);
              form.setFieldsValue({ details: [{ quantity: 1 }] });
            }}>
              <Radio.Button value="FEFO">Tự động FEFO (Hết hạn trước)</Radio.Button>
              <Radio.Button value="FIFO">Tự động FIFO (Nhập trước)</Radio.Button>
              <Radio.Button value="MANUAL">Chọn đích danh Lô / Mã vạch</Radio.Button>
            </Radio.Group>
          </div>

          <Divider orientation="left">Chi tiết hàng xuất</Divider>
          <Form.List name="details">
            {(fields, { add, remove }) => (
              <>
                {fields.map(({ key, name, ...restField }) => (
                  <Space key={key} style={{ display: 'flex', marginBottom: 8 }} align="baseline">
                    {exportMode === 'MANUAL' ? (
                      <Form.Item {...restField} name={[name, 'inventoryBatchId']} rules={[{ required: true, message: 'Chọn lô hàng' }]} style={{ width: 450 }}>
                        <Select
                          showSearch
                          optionFilterProp="label"
                          placeholder={selectedWarehouseId ? 'Tìm theo tên SP, mã lô hoặc quét mã vạch' : 'Chọn Kho xuất trước'}
                          disabled={!selectedWarehouseId}
                          options={warehouseBatches.map((b) => ({
                            value: b.id,
                            label: `${b.productName} | Lô: ${b.batchCode} | BC: ${b.barcode} | Tồn: ${b.remainingQuantity}`,
                          }))}
                          onChange={(bid) => {
                            const batch = warehouseBatches.find((b) => b.id === bid);
                            if (batch) {
                              const details = form.getFieldValue('details');
                              details[name].unitPrice = batch.salePrice;
                              form.setFieldsValue({ details });
                            }
                          }}
                        />
                      </Form.Item>
                    ) : (
                      <Form.Item {...restField} name={[name, 'productId']} rules={[{ required: true, message: 'Chọn SP' }]} style={{ width: 450 }}>
                        <Select
                          showSearch
                          optionFilterProp="label"
                          placeholder={selectedWarehouseId ? 'Chọn sản phẩm (tự động trừ lô)' : 'Chọn Kho xuất trước'}
                          disabled={!selectedWarehouseId}
                          options={products.map((p) => ({
                            value: p.id,
                            label: `${p.sku} - ${p.name} (Tổng tồn tại kho: ${getProductTotalInWarehouse(p.id)})`,
                          }))}
                        />
                      </Form.Item>
                    )}
                    <Form.Item {...restField} name={[name, 'quantity']} rules={[{ required: true }]}>
                      <InputNumber min={1} placeholder="SL" style={{ width: 90 }} />
                    </Form.Item>
                    <Form.Item {...restField} name={[name, 'unitPrice']}>
                      <InputNumber min={0} placeholder={exportMode === 'MANUAL' ? 'Giá xuất' : 'Giá bán (để trống lấy theo lô)'} style={{ width: 190 }} />
                    </Form.Item>
                    {fields.length > 1 && <Button danger icon={<DeleteOutlined />} onClick={() => remove(name)} />}
                  </Space>
                ))}
                <Button type="dashed" onClick={() => add({ quantity: 1 })} block icon={<PlusOutlined />}>
                  Thêm dòng hàng xuất
                </Button>
              </>
            )}
          </Form.List>

          <Space style={{ width: '100%', marginTop: 16 }} size="middle" wrap>
            <Form.Item name="paidAmount" label="Khách trả ngay (VNĐ)">
              <InputNumber min={0} style={{ width: 200 }} />
            </Form.Item>
            <Form.Item name="dueDate" label="Hạn thanh toán công nợ">
              <DatePicker style={{ width: 200 }} />
            </Form.Item>
            <Form.Item name="note" label="Ghi chú" style={{ width: 300 }}>
              <Input />
            </Form.Item>
          </Space>
        </Form>
      </Modal>
    </div>
  );
}
