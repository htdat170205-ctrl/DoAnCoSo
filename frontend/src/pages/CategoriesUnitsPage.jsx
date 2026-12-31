import { useEffect, useState } from 'react';
import { Tabs, Table, Button, Space, Modal, Form, Input, Switch, Tag, message, Popconfirm, Typography } from 'antd';
import { PlusOutlined, EditOutlined, DeleteOutlined } from '@ant-design/icons';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination } from '../api/client';
import { useAuth } from '../context/AuthContext';

const { Title } = Typography;

export default function CategoriesUnitsPage() {
  const { hasRole } = useAuth();
  const canEdit = hasRole('Admin', 'Warehouse');
  const [categories, setCategories] = useState([]);
  const [catTotal, setCatTotal] = useState(0);
  const [catPage, setCatPage] = useState(1);
  const [catPageSize, setCatPageSize] = useState(DEFAULT_PAGE_SIZE);
  const [catSearch, setCatSearch] = useState('');
  const [catAppliedSearch, setCatAppliedSearch] = useState('');

  const [units, setUnits] = useState([]);
  const [unitTotal, setUnitTotal] = useState(0);
  const [unitPage, setUnitPage] = useState(1);
  const [unitPageSize, setUnitPageSize] = useState(DEFAULT_PAGE_SIZE);
  const [unitSearch, setUnitSearch] = useState('');
  const [unitAppliedSearch, setUnitAppliedSearch] = useState('');

  const [modal, setModal] = useState({ open: false, type: 'category', editing: null });
  const [form] = Form.useForm();

  const loadCategories = async () => {
    const { data } = await client.get('/categories', {
      params: { search: catAppliedSearch || undefined, page: catPage, pageSize: catPageSize },
    });
    setCategories(data.items);
    setCatTotal(data.totalCount);
  };

  const loadUnits = async () => {
    const { data } = await client.get('/units', {
      params: { search: unitAppliedSearch || undefined, page: unitPage, pageSize: unitPageSize },
    });
    setUnits(data.items);
    setUnitTotal(data.totalCount);
  };

  useEffect(() => { loadCategories(); }, [catPage, catPageSize, catAppliedSearch]);
  useEffect(() => { loadUnits(); }, [unitPage, unitPageSize, unitAppliedSearch]);

  const openModal = (type, editing = null) => {
    setModal({ open: true, type, editing });
    form.resetFields();
    form.setFieldsValue(editing || (type === 'category' ? { requiresExpiryDate: false } : {}));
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
      if (modal.type === 'category') loadCategories();
      else loadUnits();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi lưu dữ liệu');
    }
  };

  const handleDelete = async (type, id) => {
    try {
      await client.delete(`/${type === 'category' ? 'categories' : 'units'}/${id}`);
      message.success('Đã xóa');
      if (type === 'category') loadCategories();
      else loadUnits();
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
                <Space style={{ marginBottom: 12 }} wrap>
                  <Input.Search
                    placeholder="Tìm loại sản phẩm..."
                    value={catSearch}
                    onChange={(e) => { setCatSearch(e.target.value); if (!e.target.value) { setCatPage(1); setCatAppliedSearch(''); } }}
                    onSearch={(v) => { setCatPage(1); setCatAppliedSearch(v.trim()); }}
                    style={{ width: 240 }}
                    allowClear
                  />
                  {canEdit && <Button type="primary" icon={<PlusOutlined />} onClick={() => openModal('category')}>Thêm loại SP</Button>}
                </Space>
                <Table
                  dataSource={categories}
                  rowKey="id"
                  pagination={buildTablePagination(catPage, catPageSize, catTotal, (p, ps) => { setCatPage(p); setCatPageSize(ps); })}
                  columns={[
                    { title: 'Tên loại', dataIndex: 'name' },
                    { title: 'Mô tả', dataIndex: 'description' },
                    {
                      title: 'Hạn sử dụng',
                      dataIndex: 'requiresExpiryDate',
                      width: 150,
                      render: (v) => v ? <Tag color="volcano">Bắt buộc nhập HSD</Tag> : <Tag>Không bắt buộc</Tag>,
                    },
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
                <Space style={{ marginBottom: 12 }} wrap>
                  <Input.Search
                    placeholder="Tìm đơn vị tính..."
                    value={unitSearch}
                    onChange={(e) => { setUnitSearch(e.target.value); if (!e.target.value) { setUnitPage(1); setUnitAppliedSearch(''); } }}
                    onSearch={(v) => { setUnitPage(1); setUnitAppliedSearch(v.trim()); }}
                    style={{ width: 240 }}
                    allowClear
                  />
                  {canEdit && <Button type="primary" icon={<PlusOutlined />} onClick={() => openModal('unit')}>Thêm ĐVT</Button>}
                </Space>
                <Table
                  dataSource={units}
                  rowKey="id"
                  pagination={buildTablePagination(unitPage, unitPageSize, unitTotal, (p, ps) => { setUnitPage(p); setUnitPageSize(ps); })}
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
            <>
              <Form.Item name="description" label="Mô tả"><Input.TextArea rows={2} /></Form.Item>
              <Form.Item
                name="requiresExpiryDate"
                label="Bắt buộc nhập hạn sử dụng khi nhập kho"
                valuePropName="checked"
                extra="Bật cho thực phẩm, đồ uống, gia vị, dược phẩm... Hệ thống sẽ chặn lưu phiếu nhập nếu để trống hạn sử dụng."
              >
                <Switch checkedChildren="Bắt buộc" unCheckedChildren="Không" />
              </Form.Item>
            </>
          ) : (
            <Form.Item name="symbol" label="Ký hiệu"><Input /></Form.Item>
          )}
        </Form>
      </Modal>
    </div>
  );
}
