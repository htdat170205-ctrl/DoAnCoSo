import { useEffect, useState } from 'react';
import { Table, Button, Modal, Form, Select, InputNumber, Input, Space, Tag, message, Typography } from 'antd';
import { PlusOutlined, DeleteOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import client from '../api/client';

const { Title } = Typography;

export default function StockAdjustmentPage() {
  const [list, setList] = useState([]);
  const [warehouses, setWarehouses] = useState([]);
  const [batches, setBatches] = useState([]);
  const [modalOpen, setModalOpen] = useState(false);
  const [selectedWarehouseId, setSelectedWarehouseId] = useState(null);
  const [form] = Form.useForm();

  const loadData = async () => {
    const [aRes, wRes, bRes] = await Promise.all([
      client.get('/stockadjustments'),
      client.get('/warehouses'),
      client.get('/products/batches', { params: { inStockOnly: false } }),
    ]);
    setList(aRes.data);
    setWarehouses(wRes.data);
    setBatches(bRes.data);
  };

  useEffect(() => { loadData(); }, []);

  const warehouseBatches = batches.filter((b) => !selectedWarehouseId || b.warehouseId === selectedWarehouseId);

  const handleCreate = async (values) => {
    try {
      await client.post('/stockadjustments', values);
      message.success('Đã lưu phiếu kiểm kê điều chỉnh!');
      setModalOpen(false);
      form.resetFields();
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi kiểm kê');
    }
  };

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16 }}>
        <Title level={4} style={{ margin: 0 }}>Kiểm kê & Điều chỉnh Tồn kho theo Lô</Title>
        <Button type="primary" icon={<PlusOutlined />} onClick={() => {
          setSelectedWarehouseId(null);
          form.setFieldsValue({ details: [{ actualQuantity: 0 }] });
          setModalOpen(true);
        }}>Lập phiếu kiểm kê</Button>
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
                { title: 'Tồn hệ thống', dataIndex: 'systemQuantity', align: 'right' },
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
          { title: 'Mã phiếu', dataIndex: 'code', width: 170 },
          { title: 'Ngày kiểm kê', dataIndex: 'adjustmentDate', render: (v) => dayjs(v).format('DD/MM/YYYY HH:mm') },
          { title: 'Kho', dataIndex: 'warehouseName' },
          { title: 'Lý do', dataIndex: 'reason' },
          { title: 'Người lập', dataIndex: 'createdBy' },
        ]}
      />

      <Modal title="Phiếu Kiểm kê & Điều chỉnh theo Lô" open={modalOpen} onCancel={() => setModalOpen(false)} onOk={() => form.submit()} width={760} okText="Xác nhận điều chỉnh" cancelText="Hủy">
        <Form form={form} layout="vertical" onFinish={handleCreate}>
          <Space style={{ width: '100%' }} size="middle">
            <Form.Item name="warehouseId" label="Kho kiểm kê" rules={[{ required: true }]} style={{ width: 240 }}>
              <Select options={warehouses.map((w) => ({ value: w.id, label: w.name }))} onChange={setSelectedWarehouseId} />
            </Form.Item>
            <Form.Item name="reason" label="Lý do kiểm kê" style={{ width: 440 }}>
              <Input placeholder="Kiểm kê định kỳ / hao hụt..." />
            </Form.Item>
          </Space>

          <Form.List name="details">
            {(fields, { add, remove }) => (
              <>
                {fields.map(({ key, name, ...restField }) => (
                  <Space key={key} style={{ display: 'flex', marginBottom: 8 }} align="baseline">
                    <Form.Item {...restField} name={[name, 'inventoryBatchId']} rules={[{ required: true }]} style={{ width: 460 }}>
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
                    <Form.Item {...restField} name={[name, 'actualQuantity']} rules={[{ required: true }]}>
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
    </div>
  );
}
