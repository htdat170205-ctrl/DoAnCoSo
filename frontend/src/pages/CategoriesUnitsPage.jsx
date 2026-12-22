import { useEffect, useState } from 'react';
import { Tabs, Table, Button, Space, Modal, Form, Input, message, Popconfirm, Typography } from 'antd';
import { PlusOutlined, EditOutlined, DeleteOutlined } from '@ant-design/icons';
import client from '../api/client';
import { useAuth } from '../context/AuthContext';

const { Title } = Typography;

export default function CategoriesUnitsPage() {
  const { hasRole } = useAuth();
  const canEdit = hasRole('Admin', 'Warehouse');
  const [categories, setCategories] = useState([]);
  const [units, setUnits] = useState([]);
  const [modal, setModal] = useState({ open: false, type: 'category', editing: null });
  const [form] = Form.useForm();

  const loadData = async () => {
    const [cRes, uRes] = await Promise.all([client.get('/categories'), client.get('/units')]);
    setCategories(cRes.data);
    setUnits(uRes.data);
  };

  useEffect(() => { loadData(); }, []);

  const openModal = (type, editing = null) => {
    setModal({ open: true, type, editing });
    form.setFieldsValue(editing || {});
  };

  const handleSave = async (values) => {
    const url = modal.type === 'category' ? '/categories' : '/units';
    try {
      if (modal.editing) {
        await client.put(`${url}/${modal.editing.id}`, values);
      } else {
        await client.post(url, values);
      }
      message.success('Lưu thành công');
      setModal({ ...modal, open: false });
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi lưu dữ liệu');
    }
  };

  const handleDelete = async (type, id) => {
    try {
      await client.delete(`/${type === 'category' ? 'categories' : 'units'}/${id}`);
      message.success('Đã xóa');
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Không thể xóa');
    }
  };

  return (
    <div>
      <Title level={4}>Loại sản phẩm & Đơn vị tính</Title>
      <Tabs
        items={[
          {
            key: 'cat',
            label: 'Loại sản phẩm',
            children: (
              <>
                {canEdit && <Button type="primary" icon={<PlusOutlined />} style={{ marginBottom: 12 }} onClick={() => openModal('category')}>Thêm loại SP</Button>}
                <Table
                  dataSource={categories}
                  rowKey="id"
                  columns={[
                    { title: 'Tên loại', dataIndex: 'name' },
                    { title: 'Mô tả', dataIndex: 'description' },
                    ...(canEdit ? [{
                      title: 'Thao tác',
                      width: 110,
                      render: (_, r) => (
                        <Space>
                          <Button size="small" icon={<EditOutlined />} onClick={() => openModal('category', r)} />
                          <Popconfirm title="Xóa loại này?" onConfirm={() => handleDelete('category', r.id)}>
                            <Button size="small" danger icon={<DeleteOutlined />} />
                          </Popconfirm>
                        </Space>
                      ),
                    }] : []),
                  ]}
                />
              </>
            ),
          },
          {
            key: 'unit',
            label: 'Đơn vị tính',
            children: (
              <>
                {canEdit && <Button type="primary" icon={<PlusOutlined />} style={{ marginBottom: 12 }} onClick={() => openModal('unit')}>Thêm ĐVT</Button>}
                <Table
                  dataSource={units}
                  rowKey="id"
                  columns={[
                    { title: 'Tên đơn vị', dataIndex: 'name' },
                    { title: 'Ký hiệu', dataIndex: 'symbol' },
                    ...(canEdit ? [{
                      title: 'Thao tác',
                      width: 110,
                      render: (_, r) => (
                        <Space>
                          <Button size="small" icon={<EditOutlined />} onClick={() => openModal('unit', r)} />
                          <Popconfirm title="Xóa ĐVT này?" onConfirm={() => handleDelete('unit', r.id)}>
                            <Button size="small" danger icon={<DeleteOutlined />} />
                          </Popconfirm>
                        </Space>
                      ),
                    }] : []),
                  ]}
                />
              </>
            ),
          },
        ]}
      />
      <Modal
        title={modal.editing ? 'Cập nhật' : 'Thêm mới'}
        open={modal.open}
        onCancel={() => setModal({ ...modal, open: false })}
        onOk={() => form.submit()}
        okText="Lưu"
        cancelText="Hủy"
      >
        <Form form={form} layout="vertical" onFinish={handleSave}>
          <Form.Item name="name" label="Tên" rules={[{ required: true }]}>
            <Input />
          </Form.Item>
          {modal.type === 'category' ? (
            <Form.Item name="description" label="Mô tả"><Input.TextArea rows={2} /></Form.Item>
          ) : (
            <Form.Item name="symbol" label="Ký hiệu"><Input /></Form.Item>
          )}
        </Form>
      </Modal>
    </div>
  );
}
