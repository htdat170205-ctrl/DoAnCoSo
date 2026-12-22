import { useEffect, useState } from 'react';
import { Table, Button, Modal, Form, Input, Select, Switch, Tag, message, Typography } from 'antd';
import { PlusOutlined, EditOutlined } from '@ant-design/icons';
import client from '../api/client';

const { Title } = Typography;

export default function UsersPage() {
  const [users, setUsers] = useState([]);
  const [modalOpen, setModalOpen] = useState(false);
  const [editing, setEditing] = useState(null);
  const [form] = Form.useForm();

  const loadData = async () => {
    const { data } = await client.get('/users');
    setUsers(data);
  };

  useEffect(() => { loadData(); }, []);

  const openModal = (record = null) => {
    setEditing(record);
    form.setFieldsValue(record || { role: 'Warehouse', isActive: true });
    setModalOpen(true);
  };

  const handleSave = async (values) => {
    try {
      if (editing) {
        await client.put(`/users/${editing.id}`, values);
      } else {
        await client.post('/users', values);
      }
      message.success('Lưu tài khoản thành công');
      setModalOpen(false);
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi lưu tài khoản');
    }
  };

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16 }}>
        <Title level={4} style={{ margin: 0 }}>Quản lý Người dùng & Phân quyền</Title>
        <Button type="primary" icon={<PlusOutlined />} onClick={() => openModal()}>Thêm tài khoản</Button>
      </div>
      <Table
        dataSource={users}
        rowKey="id"
        columns={[
          { title: 'Tên đăng nhập', dataIndex: 'username' },
          { title: 'Họ tên', dataIndex: 'fullName' },
          { title: 'Email', dataIndex: 'email' },
          { title: 'Vai trò', dataIndex: 'role', render: (r) => <Tag color="blue">{r}</Tag> },
          { title: 'Trạng thái', dataIndex: 'isActive', render: (v) => <Tag color={v ? 'green' : 'red'}>{v ? 'Hoạt động' : 'Khóa'}</Tag> },
          { title: 'Thao tác', render: (_, r) => <Button size="small" icon={<EditOutlined />} onClick={() => openModal(r)} /> },
        ]}
      />
      <Modal title={editing ? 'Cập nhật tài khoản' : 'Tạo tài khoản'} open={modalOpen} onCancel={() => setModalOpen(false)} onOk={() => form.submit()} okText="Lưu" cancelText="Hủy">
        <Form form={form} layout="vertical" onFinish={handleSave}>
          {!editing && (
            <>
              <Form.Item name="username" label="Tên đăng nhập" rules={[{ required: true }]}><Input /></Form.Item>
              <Form.Item name="password" label="Mật khẩu" rules={[{ required: true, min: 6 }]}><Input.Password /></Form.Item>
            </>
          )}
          <Form.Item name="fullName" label="Họ và tên" rules={[{ required: true }]}><Input /></Form.Item>
          <Form.Item name="email" label="Email"><Input /></Form.Item>
          <Form.Item name="role" label="Vai trò" rules={[{ required: true }]}>
            <Select options={[
              { value: 'Admin', label: 'Admin (Quản trị viên)' },
              { value: 'Warehouse', label: 'Warehouse (Thủ kho)' },
              { value: 'Accountant', label: 'Accountant (Kế toán)' },
            ]} />
          </Form.Item>
          {editing && (
            <Form.Item name="isActive" label="Kích hoạt" valuePropName="checked"><Switch /></Form.Item>
          )}
        </Form>
      </Modal>
    </div>
  );
}
