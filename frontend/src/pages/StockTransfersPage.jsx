import { useEffect, useState } from 'react';
import { Table, Button, Modal, Form, Select, InputNumber, Input, Space, message, Typography, Divider } from 'antd';
import { PlusOutlined, DeleteOutlined, SwapOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import client from '../api/client';

const { Title } = Typography;

export default function StockTransfersPage() {
  const [list, setList] = useState([]);
  const [warehouses, setWarehouses] = useState([]);
  const [batches, setBatches] = useState([]);
  const [modalOpen, setModalOpen] = useState(false);
  const [sourceWarehouseId, setSourceWarehouseId] = useState(null);
  const [form] = Form.useForm();

  const loadData = async () => {
    const [tRes, wRes, bRes] = await Promise.all([
      client.get('/stocktransfers'),
      client.get('/warehouses'),
      client.get('/products/batches', { params: { inStockOnly: true } }),
    ]);
    setList(tRes.data);
    setWarehouses(wRes.data);
    setBatches(bRes.data);
  };

  useEffect(() => { loadData(); }, []);

  const srcBatches = batches.filter((b) => !sourceWarehouseId || b.warehouseId === sourceWarehouseId);

  const handleCreate = async (values) => {
    try {
      await client.post('/stocktransfers', values);
      message.success('Chuyển kho nội bộ thành công!');
      setModalOpen(false);
      form.resetFields();
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi chuyển kho');
    }
  };

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16 }}>
        <Title level={4} style={{ margin: 0 }}>Chuyển Kho Nội Bộ</Title>
        <Button type="primary" icon={<PlusOutlined />} onClick={() => {
          setSourceWarehouseId(null);
          form.setFieldsValue({ details: [{ quantity: 1 }] });
          setModalOpen(true);
        }}>Lập phiếu chuyển kho</Button>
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
                { title: 'Lô nguồn', dataIndex: 'sourceBatchCode', width: 160 },
                { title: 'Lô đích', dataIndex: 'destinationBatchCode', width: 190 },
                { title: 'Mã vạch', dataIndex: 'barcode', width: 140 },
                { title: 'Số lượng chuyển', dataIndex: 'quantity', align: 'right' },
              ]}
            />
          ),
        }}
        columns={[
          { title: 'Mã phiếu', dataIndex: 'code', width: 170 },
          { title: 'Ngày chuyển', dataIndex: 'transferDate', render: (v) => dayjs(v).format('DD/MM/YYYY HH:mm') },
          { title: 'Từ kho', dataIndex: 'sourceWarehouseName' },
          { title: '', width: 40, render: () => <SwapOutlined /> },
          { title: 'Đến kho', dataIndex: 'destinationWarehouseName' },
          { title: 'Ghi chú', dataIndex: 'note' },
          { title: 'Người lập', dataIndex: 'createdBy' },
        ]}
      />

      <Modal title="Lập Phiếu Chuyển Kho Nội Bộ" open={modalOpen} onCancel={() => setModalOpen(false)} onOk={() => form.submit()} width={760} okText="Xác nhận chuyển kho" cancelText="Hủy">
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
    </div>
  );
}
