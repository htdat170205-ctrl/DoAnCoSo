import { useEffect, useState } from 'react';
import { Table, Button, Space, Modal, Form, Input, InputNumber, Select, Tag, Switch, message, Popconfirm, Typography } from 'antd';
import { PlusOutlined, EditOutlined, DeleteOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination, formatCurrency } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { SEARCHABLE_SELECT_PROPS, renderRemainingLifeTag } from '../utils/search';

const { Title } = Typography;

export default function ProductsPage() {
  const { hasRole } = useAuth();
  const canEdit = hasRole('Admin', 'Warehouse');
  const [products, setProducts] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(DEFAULT_PAGE_SIZE);
  const [categories, setCategories] = useState([]);
  const [units, setUnits] = useState([]);
  const [warehouses, setWarehouses] = useState([]);
  const [warehouseId, setWarehouseId] = useState(null);
  const [lowStockOnly, setLowStockOnly] = useState(false);
  const [search, setSearch] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');
  const [loading, setLoading] = useState(false);
  const [modalOpen, setModalOpen] = useState(false);
  const [editing, setEditing] = useState(null);
  const [form] = Form.useForm();

  useEffect(() => {
    Promise.all([
      client.get('/categories/options'),
      client.get('/units/options'),
      client.get('/warehouses/options'),
    ]).then(([cRes, uRes, wRes]) => {
      setCategories(cRes.data);
      setUnits(uRes.data);
      setWarehouses(wRes.data);
    });
  }, []);

  const loadData = async (targetPage = page, targetPageSize = pageSize, targetSearch = appliedSearch) => {
    setLoading(true);
    try {
      const { data } = await client.get('/products', {
        params: {
          warehouseId: warehouseId || undefined,
          search: targetSearch || undefined,
          lowStockOnly,
          page: targetPage,
          pageSize: targetPageSize,
        },
      });
      setProducts(data.items);
      setTotalCount(data.totalCount);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadData(page, pageSize, appliedSearch);
  }, [warehouseId, lowStockOnly, page, pageSize, appliedSearch]);

  const openModal = (record = null) => {
    setEditing(record);
    form.resetFields();
    form.setFieldsValue(record || { minStockLevel: 10, isActive: true });
    setModalOpen(true);
  };

  const handleSave = async (values) => {
    try {
      if (editing) {
        await client.put(`/products/${editing.id}`, values);
        message.success('Cập nhật sản phẩm thành công');
      } else {
        await client.post('/products', values);
        message.success('Thêm sản phẩm thành công');
      }
      setModalOpen(false);
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi lưu sản phẩm');
    }
  };

  const handleDelete = async (id) => {
    try {
      await client.delete(`/products/${id}`);
      message.success('Đã xóa sản phẩm');
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Không thể xóa');
    }
  };

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16, flexWrap: 'wrap', gap: 8 }}>
        <Title level={4} style={{ margin: 0 }}>Danh mục Sản phẩm & Tồn kho theo Lô</Title>
        <Space wrap>
          <Input.Search
            placeholder="Tìm SKU hoặc tên..."
            value={search}
            onChange={(e) => {
              setSearch(e.target.value);
              if (!e.target.value) {
                setPage(1);
                setAppliedSearch('');
              }
            }}
            onSearch={(val) => {
              setPage(1);
              setAppliedSearch(val.trim());
            }}
            style={{ width: 220 }}
            allowClear
          />
          <Select
            {...SEARCHABLE_SELECT_PROPS}
            placeholder="Tất cả kho"
            allowClear
            style={{ width: 180 }}
            value={warehouseId}
            onChange={(v) => { setPage(1); setWarehouseId(v); }}
            options={warehouses.map((w) => ({ value: w.id, label: w.name }))}
          />
          <Space>
            <span>Dưới mức tối thiểu:</span>
            <Switch checked={lowStockOnly} onChange={(v) => { setPage(1); setLowStockOnly(v); }} />
          </Space>
          {canEdit && <Button type="primary" icon={<PlusOutlined />} onClick={() => openModal()}>Thêm sản phẩm</Button>}
        </Space>
      </div>

      <Table
        dataSource={products}
        rowKey="id"
        loading={loading}
        pagination={buildTablePagination(page, pageSize, totalCount, (p, ps) => { setPage(p); setPageSize(ps); })}
        expandable={{
          expandedRowRender: (r) => (
            <Table
              dataSource={r.batches}
              rowKey="id"
              pagination={false}
              size="small"
              columns={[
                { title: 'Mã lô', dataIndex: 'batchCode', width: 160 },
                { title: 'Mã vạch (Barcode)', dataIndex: 'barcode', width: 150 },
                { title: 'Kho', dataIndex: 'warehouseName', width: 130 },
                { title: 'Ngày nhập', dataIndex: 'importDate', width: 105, render: (v) => dayjs(v).format('DD/MM/YYYY') },
                { title: 'Ngày SX', dataIndex: 'manufactureDate', width: 105, render: (v) => v ? dayjs(v).format('DD/MM/YYYY') : '-' },
                { title: 'Hạn SD', dataIndex: 'expiryDate', width: 105, render: (v) => v ? dayjs(v).format('DD/MM/YYYY') : '-' },
                {
                  title: '% Vòng đời',
                  dataIndex: 'remainingLifePercent',
                  width: 125,
                  render: (v, b) => {
                    const tag = renderRemainingLifeTag(v, b.isExpired);
                    if (tag) return <Tag color={tag.color}>{tag.text}</Tag>;
                    if (b.isExpired) return <Tag color="red">Hết hạn</Tag>;
                    if (b.isNearExpiry) return <Tag color="orange">Cận hạn</Tag>;
                    return '-';
                  },
                },
                { title: 'Giá nhập', dataIndex: 'importPrice', align: 'right', render: formatCurrency },
                { title: 'Giá bán', dataIndex: 'salePrice', align: 'right', render: formatCurrency },
                { title: 'Tồn lô', dataIndex: 'remainingQuantity', align: 'right', render: (v) => <Tag color={v > 0 ? 'blue' : 'default'}>{v}</Tag> },
                { title: 'Giữ chỗ', dataIndex: 'reservedQuantity', align: 'right', render: (v) => v > 0 ? <Tag color="orange">{v}</Tag> : 0 },
                { title: 'Khả dụng', dataIndex: 'availableQuantity', align: 'right', render: (v) => <Tag color={v > 0 ? 'green' : 'default'}>{v}</Tag> },
              ]}
            />
          ),
        }}
        columns={[
          { title: 'SKU', dataIndex: 'sku', width: 95 },
          { title: 'Tên sản phẩm', dataIndex: 'name' },
          { title: 'Quy cách', dataIndex: 'specification' },
          {
            title: 'Loại',
            dataIndex: 'categoryName',
            render: (v, r) => (
              <Space size={4}>
                <span>{v}</span>
                {r.requiresExpiryDate && <Tag color="volcano" style={{ fontSize: 11 }}>Cần HSD</Tag>}
              </Space>
            ),
          },
          { title: 'ĐVT', dataIndex: 'unitName', width: 80 },
          {
            title: 'Tổng tồn',
            dataIndex: 'totalStock',
            align: 'right',
            render: (val, r) => (
              <Tag color={r.isLowStock ? 'red' : 'green'}>
                {val} {r.isLowStock ? '(Sắp hết)' : ''}
              </Tag>
            ),
          },
          {
            title: 'Số lô đang có',
            render: (_, r) => <Tag>{r.batches?.filter((b) => b.remainingQuantity > 0).length || 0} lô</Tag>,
          },
          ...(canEdit
            ? [{
                title: 'Thao tác',
                width: 110,
                render: (_, r) => (
                  <Space>
                    <Button size="small" icon={<EditOutlined />} onClick={() => openModal(r)} />
                    <Popconfirm title="Xóa sản phẩm này?" onConfirm={() => handleDelete(r.id)}>
                      <Button size="small" danger icon={<DeleteOutlined />} />
                    </Popconfirm>
                  </Space>
                ),
              }]
            : []),
        ]}
      />

      <Modal title={editing ? 'Sửa sản phẩm' : 'Thêm sản phẩm'} open={modalOpen} onCancel={() => setModalOpen(false)} onOk={() => form.submit()} okText="Lưu" cancelText="Hủy">
        <Form form={form} layout="vertical" onFinish={handleSave}>
          <Form.Item name="sku" label="Mã sản phẩm (SKU)" rules={[{ required: true }]}>
            <Input placeholder="VD: SP005" />
          </Form.Item>
          <Form.Item name="name" label="Tên sản phẩm (ghi cụ thể)" rules={[{ required: true }]}>
            <Input placeholder="VD: Mì Hảo Hảo tôm chua cay" />
          </Form.Item>
          <Form.Item name="specification" label="Quy cách đóng gói" rules={[{ required: true }]}>
            <Input placeholder="VD: Thùng 30 gói x 75g" />
          </Form.Item>
          <Space style={{ width: '100%' }} size="middle">
            <Form.Item name="categoryId" label="Loại sản phẩm" rules={[{ required: true }]} style={{ flex: 1, minWidth: 200 }}>
              <Select {...SEARCHABLE_SELECT_PROPS} options={categories.map((c) => ({ value: c.id, label: c.name }))} />
            </Form.Item>
            <Form.Item name="unitId" label="Đơn vị tính" rules={[{ required: true }]} style={{ flex: 1, minWidth: 160 }}>
              <Select {...SEARCHABLE_SELECT_PROPS} options={units.map((u) => ({ value: u.id, label: u.name }))} />
            </Form.Item>
          </Space>
          <Space style={{ width: '100%' }} size="middle">
            <Form.Item name="minStockLevel" label="Mức tồn tối thiểu" rules={[{ required: true }]}>
              <InputNumber min={0} style={{ width: 160 }} />
            </Form.Item>
            <Form.Item name="isActive" label="Đang kinh doanh" valuePropName="checked">
              <Switch />
            </Form.Item>
          </Space>
        </Form>
      </Modal>
    </div>
  );
}
