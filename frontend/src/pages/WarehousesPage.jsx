import { useEffect, useState } from 'react';
import { Table, Button, Space, Modal, Form, Input, Switch, Tag, message, Popconfirm, Typography } from 'antd';
import { PlusOutlined, EditOutlined, DeleteOutlined } from '@ant-design/icons';
import client from '../api/client';
import { useAuth } from '../context/AuthContext';

const { Title } = Typography;

export default function WarehousesPage() {
  const { hasRole } = useAuth();
  const canEdit = hasRole('Admin', 'Warehouse');
  const [warehouses, setWarehouses] = useState([]);
  const [modalOpen, setModalOpen] = useState(false);
  const [editing, setEditing] = useState(null);
  const [form] = Form.useForm();

  const loadData = async () => {
    const { data } = await client.get('/warehouses');
    setWarehouses(data);
  };

  useEffect(() => { loadData(); }, []);

  const openModal = (record = null) => {
    setEditing(record);
    form.setFieldsValue(record || { isActive: true });
    setModalOpen(true);
  };

  const handleSave = async (values) => {
    try {
      if (editing) {
        await client.put(`/warehouses/${editing.id}`, values);
      } else {
        await client.post('/warehouses', values);
      }
      message.success('Lưu kho thành công');
      setModalOpen(false);
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi lưu kho');
    }
  };

  const handleDelete = async (id) => {
    try {
      await client.delete(`/warehouses/${id}`);
      message.success('Đã xóa kho');
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Không thể xóa kho');
    }
  };

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16 }}>
        <Title level={4} style={{ margin: 0 }}>Danh sách Kho hàng</Title>
        {canEdit && <Button type="primary" icon={<PlusOutlined />} onClick={() => openModal()}>Thêm kho</Button>}
      </div>
      <Table
        dataSource={warehouses}
        rowKey="id"
        columns={[
          { title: 'Mã kho', dataIndex: 'code', width: 120 },
          { title: 'Tên kho', dataIndex: 'name' },
          { title: 'Địa chỉ', dataIndex: 'address' },
          { title: 'Trạng thái', dataIndex: 'isActive', render: (v) => <Tag color={v ? 'green' : 'default'}>{v ? 'Hoạt động' : 'Ngưng'}</Tag> },
          ...(canEdit ? [{
            title: 'Thao tác',
            width: 110,
            render: (_, r) => (
              <Space>
                <Button size="small" icon={<EditOutlined />} onClick={() => openModal(r)} />
                {hasRole('Admin') && (
                  <Popconfirm title="Xóa kho này?" onConfirm={() => handleDelete(r.id)}>
                    <Button size="small" danger icon={<DeleteOutlined />} />
                  </Popconfirm>
                )}
              </Space>
            ),
          }] : []),
        ]}
      />
      <Modal title={editing ? 'Sửa kho' : 'Thêm kho'} open={modalOpen} onCancel={() => setModalOpen(false)} onOk={() => form.submit()} okText="Lưu" cancelText="Hủy">
        <Form form={form} layout="vertical" onFinish={handleSave}>
          <Form.Item name="code" label="Mã kho" rules={[{ required: true }]}><Input /></Form.Item>
          <Form.Item name="name" label="Tên kho" rules={[{ required: true }]}><Input /></Form.Item>
          <Form.Item name="address" label="Địa chỉ"><Input /></Form.Item>
          <Form.Item name="isActive" label="Đang hoạt động" valuePropName="checked"><Switch /></Form.Item>
        </Form>
      </Modal>
    </div>
  );
}
