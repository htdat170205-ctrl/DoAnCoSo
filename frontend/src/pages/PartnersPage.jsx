import { useEffect, useState } from 'react';
import { Table, Button, Space, Modal, Form, Input, InputNumber, Tag, message, Popconfirm, Typography } from 'antd';
import { PlusOutlined, EditOutlined, DeleteOutlined } from '@ant-design/icons';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination, formatCurrency } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { CURRENCY_INPUT_PROPS } from '../utils/search';

const { Title } = Typography;

export default function PartnersPage({ type }) {
  const isSupplier = type === 'supplier';
  const endpoint = isSupplier ? '/suppliers' : '/customers';
  const title = isSupplier ? 'Danh mục Nhà cung cấp' : 'Danh mục Khách hàng';

  const { hasRole } = useAuth();
  const canEdit = hasRole('Admin', 'Accountant');
  const [list, setList] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(DEFAULT_PAGE_SIZE);
  const [search, setSearch] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');
  const [modalOpen, setModalOpen] = useState(false);
  const [editing, setEditing] = useState(null);
  const [form] = Form.useForm();

  useEffect(() => {
    setPage(1);
    setSearch('');
    setAppliedSearch('');
  }, [type]);

  const loadData = async () => {
    const { data } = await client.get(endpoint, {
      params: { search: appliedSearch || undefined, page, pageSize },
    });
    setList(data.items);
    setTotalCount(data.totalCount);
  };

  useEffect(() => { loadData(); }, [type, page, pageSize, appliedSearch]);

  const openModal = (record = null) => {
    setEditing(record);
    form.resetFields();
    form.setFieldsValue(record || { debtLimit: 50000000 });
    setModalOpen(true);
  };

  const handleSave = async (values) => {
    try {
      if (editing) {
        await client.put(`${endpoint}/${editing.id}`, values);
      } else {
        await client.post(endpoint, values);
      }
      message.success('Lưu thành công');
      setModalOpen(false);
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi lưu dữ liệu');
    }
  };

  const handleDelete = async (id) => {
    try {
      await client.delete(`${endpoint}/${id}`);
      message.success('Đã xóa');
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Không thể xóa');
    }
  };

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16, flexWrap: 'wrap', gap: 8 }}>
        <Title level={4} style={{ margin: 0 }}>{title}</Title>
        <Space>
          <Input.Search
            placeholder="Tìm mã, tên, SĐT..."
            value={search}
            onChange={(e) => { setSearch(e.target.value); if (!e.target.value) { setPage(1); setAppliedSearch(''); } }}
            onSearch={(v) => { setPage(1); setAppliedSearch(v.trim()); }}
            style={{ width: 220 }}
            allowClear
          />
          {canEdit && <Button type="primary" icon={<PlusOutlined />} onClick={() => openModal()}>Thêm mới</Button>}
        </Space>
      </div>
      <Table
        dataSource={list}
        rowKey="id"
        pagination={buildTablePagination(page, pageSize, totalCount, (p, ps) => { setPage(p); setPageSize(ps); })}
        columns={[
          { title: 'Mã', dataIndex: 'code', width: 90 },
          { title: 'Tên đối tác', dataIndex: 'name' },
          { title: 'Điện thoại', dataIndex: 'phone', width: 120 },
          { title: 'Địa chỉ', dataIndex: 'address' },
          { title: 'Hạn mức nợ', dataIndex: 'debtLimit', align: 'right', render: formatCurrency },
          {
            title: isSupplier ? 'Nợ phải trả' : 'Nợ phải thu',
            dataIndex: 'currentDebt',
            align: 'right',
            render: (v) => <Tag color={v > 0 ? 'volcano' : 'green'}>{formatCurrency(v)}</Tag>,
          },
          ...(canEdit ? [{
            title: 'Thao tác',
            width: 110,
            render: (_, r) => (
              <Space>
                <Button size="small" icon={<EditOutlined />} onClick={() => openModal(r)} />
                {hasRole('Admin', 'Accountant') && (
                  <Popconfirm title="Xóa đối tác này?" onConfirm={() => handleDelete(r.id)}>
                    <Button size="small" danger icon={<DeleteOutlined />} />
                  </Popconfirm>
                )}
              </Space>
            ),
          }] : []),
        ]}
      />
      <Modal title={editing ? 'Cập nhật đối tác' : 'Thêm đối tác'} open={modalOpen} onCancel={() => setModalOpen(false)} onOk={() => form.submit()} okText="Lưu" cancelText="Hủy">
        <Form form={form} layout="vertical" onFinish={handleSave}>
          <Form.Item name="code" label="Mã" rules={[{ required: true }]}><Input /></Form.Item>
          <Form.Item name="name" label="Tên" rules={[{ required: true }]}><Input /></Form.Item>
          <Form.Item name="phone" label="Số điện thoại"><Input /></Form.Item>
          <Form.Item name="email" label="Email"><Input /></Form.Item>
          <Form.Item name="address" label="Địa chỉ"><Input /></Form.Item>
          <Form.Item name="debtLimit" label="Hạn mức công nợ (VNĐ)" rules={[{ required: true }]}>
            <InputNumber {...CURRENCY_INPUT_PROPS} min={0} style={{ width: '100%' }} />
          </Form.Item>
        </Form>
      </Modal>
    </div>
  );
}
