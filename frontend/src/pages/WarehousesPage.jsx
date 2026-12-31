import { useEffect, useState } from 'react';
import { Table, Button, Space, Modal, Form, Input, Switch, Tag, message, Popconfirm, Typography } from 'antd';
import { PlusOutlined, EditOutlined, DeleteOutlined } from '@ant-design/icons';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination } from '../api/client';
import { useAuth } from '../context/AuthContext';

const { Title } = Typography;

export default function WarehousesPage() {
  const { hasRole } = useAuth();
  const canEdit = hasRole('Admin', 'Warehouse');
  const [warehouses, setWarehouses] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(DEFAULT_PAGE_SIZE);
  const [search, setSearch] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');
  const [modalOpen, setModalOpen] = useState(false);
  const [editing, setEditing] = useState(null);
  const [form] = Form.useForm();

  const loadData = async () => {
    const { data } = await client.get('/warehouses', {
      params: { search: appliedSearch || undefined, page, pageSize },
    });
    setWarehouses(data.items);
    setTotalCount(data.totalCount);
  };

  useEffect(() => { loadData(); }, [page, pageSize, appliedSearch]);

  const openModal = (record = null) => {
    setEditing(record);
    form.resetFields();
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
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16, flexWrap: 'wrap', gap: 8 }}>
        <Title level={4} style={{ margin: 0 }}>Danh sách Kho hàng</Title>
        <Space>
          <Input.Search
            placeholder="Tìm mã hoặc tên kho..."
            value={search}
            onChange={(e) => { setSearch(e.target.value); if (!e.target.value) { setPage(1); setAppliedSearch(''); } }}
            onSearch={(v) => { setPage(1); setAppliedSearch(v.trim()); }}
            style={{ width: 220 }}
            allowClear
          />
          {canEdit && <Button type="primary" icon={<PlusOutlined />} onClick={() => openModal()}>Thêm kho</Button>}
        </Space>
      </div>
      <Table
        dataSource={warehouses}
        rowKey="id"
        pagination={buildTablePagination(page, pageSize, totalCount, (p, ps) => { setPage(p); setPageSize(ps); })}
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
