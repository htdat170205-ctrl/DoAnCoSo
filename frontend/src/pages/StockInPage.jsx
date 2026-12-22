import { useEffect, useState } from 'react';
import { Table, Button, Modal, Form, Select, InputNumber, DatePicker, Input, Space, Tag, Popconfirm, message, Typography, Divider } from 'antd';
import { PlusOutlined, DeleteOutlined, PrinterOutlined, StopOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import client, { formatCurrency } from '../api/client';

const { Title } = Typography;

export default function StockInPage() {
  const [list, setList] = useState([]);
  const [warehouses, setWarehouses] = useState([]);
  const [suppliers, setSuppliers] = useState([]);
  const [products, setProducts] = useState([]);
  const [modalOpen, setModalOpen] = useState(false);
  const [form] = Form.useForm();

  const loadData = async () => {
    const [siRes, wRes, sRes, pRes] = await Promise.all([
      client.get('/stockins'),
      client.get('/warehouses'),
      client.get('/suppliers'),
      client.get('/products'),
    ]);
    setList(siRes.data);
    setWarehouses(wRes.data);
    setSuppliers(sRes.data);
    setProducts(pRes.data);
  };

  useEffect(() => { loadData(); }, []);

  const handleCreate = async (values) => {
    try {
      const payload = {
        warehouseId: values.warehouseId,
        supplierId: values.supplierId,
        importDate: values.importDate ? values.importDate.toISOString() : null,
        dueDate: values.dueDate ? values.dueDate.toISOString() : null,
        paidAmount: values.paidAmount || 0,
        note: values.note,
        details: values.details.map((d) => ({
          ...d,
          expiryDate: d.expiryDate ? d.expiryDate.toISOString() : null,
        })),
      };
      await client.post('/stockins', payload);
      message.success('Tạo phiếu nhập kho & tạo lô hàng thành công!');
      setModalOpen(false);
      form.resetFields();
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi tạo phiếu nhập');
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
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16 }}>
        <Title level={4} style={{ margin: 0 }}>Phiếu Nhập Kho (Theo Lô, Mã vạch & Giá lô)</Title>
        <Button type="primary" icon={<PlusOutlined />} onClick={() => {
          form.setFieldsValue({ importDate: dayjs(), paidAmount: 0, details: [{ quantity: 1, importPrice: 0, salePrice: 0 }] });
          setModalOpen(true);
        }}>Tạo phiếu nhập</Button>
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
                {r.status !== 'Cancelled' && (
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
                        options={products.map((p) => ({ value: p.id, label: `${p.sku} - ${p.name}` }))}
                      />
                    </Form.Item>
                    <Form.Item {...restField} name={[name, 'barcode']} rules={[{ required: true, message: 'Nhập mã vạch' }]} style={{ width: 150 }}>
                      <Input placeholder="Mã vạch lô" />
                    </Form.Item>
                    <Form.Item {...restField} name={[name, 'quantity']} rules={[{ required: true }]}>
                      <InputNumber min={1} placeholder="SL" style={{ width: 80 }} />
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
            <Form.Item name="paidAmount" label="Thanh toán ngay (VNĐ)">
              <InputNumber min={0} style={{ width: 200 }} />
            </Form.Item>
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
