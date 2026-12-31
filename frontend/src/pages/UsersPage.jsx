import { useEffect, useState } from 'react';
import { Table, Button, Modal, Form, Input, Select, Switch, Tag, Space, message, Typography } from 'antd';
import { PlusOutlined, EditOutlined, KeyOutlined } from '@ant-design/icons';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination } from '../api/client';
import { SEARCHABLE_SELECT_PROPS } from '../utils/search';

const { Title } = Typography;

export default function UsersPage() {
  const [users, setUsers] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(DEFAULT_PAGE_SIZE);
  const [search, setSearch] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');
  const [modalOpen, setModalOpen] = useState(false);
  const [editing, setEditing] = useState(null);
  const [resetTarget, setResetTarget] = useState(null);
  const [form] = Form.useForm();
  const [resetForm] = Form.useForm();

  const loadData = async () => {
    const { data } = await client.get('/users', {
      params: { search: appliedSearch || undefined, page, pageSize },
    });
    setUsers(data.items);
    setTotalCount(data.totalCount);
  };

  useEffect(() => { loadData(); }, [page, pageSize, appliedSearch]);

  const openModal = (record = null) => {
    setEditing(record);
    form.resetFields();
    form.setFieldsValue(record || { role: 'Warehouse', isActive: true });
    setModalOpen(true);
  };

  const openResetModal = (record) => {
    setResetTarget(record);
    resetForm.resetFields();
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

  const handleResetPassword = async (values) => {
    if (!resetTarget) return;
    try {
      const { data } = await client.post(`/users/${resetTarget.id}/reset-password`, {
        temporaryPassword: values.temporaryPassword,
      });
      message.success(data?.message || 'Đặt lại mật khẩu tạm thành công');
      setResetTarget(null);
      resetForm.resetFields();
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi đặt lại mật khẩu');
    }
  };

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16, flexWrap: 'wrap', gap: 8 }}>
        <Title level={4} style={{ margin: 0 }}>Quản lý Người dùng & Phân quyền</Title>
        <Space>
          <Input.Search
            placeholder="Tìm username, họ tên..."
            value={search}
            onChange={(e) => { setSearch(e.target.value); if (!e.target.value) { setPage(1); setAppliedSearch(''); } }}
            onSearch={(v) => { setPage(1); setAppliedSearch(v.trim()); }}
            style={{ width: 220 }}
            allowClear
          />
          <Button type="primary" icon={<PlusOutlined />} onClick={() => openModal()}>Thêm tài khoản</Button>
        </Space>
      </div>
      <Table
        dataSource={users}
        rowKey="id"
        pagination={buildTablePagination(page, pageSize, totalCount, (p, ps) => { setPage(p); setPageSize(ps); })}
        columns={[
          { title: 'Tên đăng nhập', dataIndex: 'username' },
          { title: 'Họ tên', dataIndex: 'fullName' },
          { title: 'Email', dataIndex: 'email' },
          { title: 'Vai trò', dataIndex: 'role', render: (r) => <Tag color="blue">{r}</Tag> },
          {
            title: 'Trạng thái',
            dataIndex: 'isActive',
            render: (v, r) => (
              <Space size={4}>
                <Tag color={v ? 'green' : 'red'}>{v ? 'Hoạt động' : 'Khóa'}</Tag>
                {r.mustChangePassword && <Tag color="orange">Cần đổi MK</Tag>}
              </Space>
            ),
          },
          {
            title: 'Thao tác',
            render: (_, r) => (
              <Space>
                <Button size="small" icon={<EditOutlined />} title="Sửa tài khoản" onClick={() => openModal(r)} />
                <Button size="small" icon={<KeyOutlined />} title="Đặt mật khẩu tạm" onClick={() => openResetModal(r)}>
                  Đặt lại MK
                </Button>
              </Space>
            ),
          },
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
            <Select {...SEARCHABLE_SELECT_PROPS} options={[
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
      <Modal
        title={`Đặt lại mật khẩu tạm: ${resetTarget?.username || ''}`}
        open={!!resetTarget}
        onCancel={() => setResetTarget(null)}
        onOk={() => resetForm.submit()}
        okText="Đặt mật khẩu tạm"
        cancelText="Hủy"
      >
        <Form form={resetForm} layout="vertical" onFinish={handleResetPassword}>
          <Form.Item
            name="temporaryPassword"
            label="Mật khẩu tạm"
            rules={[
              { required: true, message: 'Vui lòng nhập mật khẩu tạm' },
              { min: 6, message: 'Mật khẩu tạm phải có ít nhất 6 ký tự' },
            ]}
          >
            <Input.Password placeholder="Tối thiểu 6 ký tự" />
          </Form.Item>
          <Form.Item
            name="confirmPassword"
            label="Xác nhận mật khẩu tạm"
            dependencies={['temporaryPassword']}
            rules={[
              { required: true, message: 'Vui lòng xác nhận mật khẩu tạm' },
              ({ getFieldValue }) => ({
                validator(_, value) {
                  if (!value || getFieldValue('temporaryPassword') === value) {
                    return Promise.resolve();
                  }
                  return Promise.reject(new Error('Mật khẩu xác nhận không khớp'));
                },
              }),
            ]}
          >
            <Input.Password placeholder="Nhập lại mật khẩu tạm" />
          </Form.Item>
        </Form>
      </Modal>
    </div>
  );
}
