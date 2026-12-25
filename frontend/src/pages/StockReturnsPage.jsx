import { useEffect, useState } from 'react';
import { Tabs, Table, Button, Modal, Form, Select, InputNumber, Input, Space, Tag, message, Typography } from 'antd';
import { PlusOutlined, DeleteOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination, formatCurrency } from '../api/client';

const { Title } = Typography;

export default function StockReturnsPage() {
  const [activeTab, setActiveTab] = useState('SalesReturn');
  const [returns, setReturns] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(DEFAULT_PAGE_SIZE);
  const [search, setSearch] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');
  const [stockOuts, setStockOuts] = useState([]);
  const [stockIns, setStockIns] = useState([]);
  const [modal, setModal] = useState({ open: false, type: 'SalesReturn' });
  const [selectedDoc, setSelectedDoc] = useState(null);
  const [form] = Form.useForm();

  const loadOptions = async () => {
    const [soRes, siRes] = await Promise.all([
      client.get('/stockouts/options'),
      client.get('/stockins/options'),
    ]);
    setStockOuts(soRes.data);
    setStockIns(siRes.data);
  };

  const loadList = async () => {
    const { data } = await client.get('/stockreturns', {
      params: { returnType: activeTab, search: appliedSearch || undefined, page, pageSize },
    });
    setReturns(data.items);
    setTotalCount(data.totalCount);
  };

  const loadData = async () => {
    await Promise.all([loadList(), loadOptions()]);
  };

  useEffect(() => { loadOptions(); }, []);
  useEffect(() => { loadList(); }, [activeTab, page, pageSize, appliedSearch]);

  const openModal = (type) => {
    setModal({ open: true, type });
    setSelectedDoc(null);
    form.resetFields();
    form.setFieldsValue({ details: [{ quantity: 1, unitPrice: 0 }] });
  };

  const handleSubmit = async (values) => {
    try {
      if (modal.type === 'SalesReturn') {
        await client.post('/stockreturns/sales-return', values);
      } else {
        await client.post('/stockreturns/purchase-return', values);
      }
      message.success('Lập phiếu hoàn trả thành công!');
      setModal({ ...modal, open: false });
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi hoàn trả hàng');
    }
  };

  const renderTable = () => (
    <Table
      dataSource={returns}
      rowKey="id"
      pagination={buildTablePagination(page, pageSize, totalCount, (p, ps) => { setPage(p); setPageSize(ps); })}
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
              { title: 'SL trả', dataIndex: 'quantity', align: 'right' },
              { title: 'Đơn giá', dataIndex: 'unitPrice', align: 'right', render: formatCurrency },
              { title: 'Thành tiền', dataIndex: 'totalPrice', align: 'right', render: formatCurrency },
            ]}
          />
        ),
      }}
      columns={[
        { title: 'Mã phiếu trả', dataIndex: 'code', width: 170 },
        { title: 'Ngày trả', dataIndex: 'returnDate', render: (v) => dayjs(v).format('DD/MM/YYYY HH:mm') },
        { title: 'Kho', dataIndex: 'warehouseName' },
        { title: 'Đối tác', dataIndex: 'partnerName' },
        { title: 'Tổng tiền hoàn', dataIndex: 'totalAmount', align: 'right', render: (v) => <Tag color="volcano">{formatCurrency(v)}</Tag> },
        { title: 'Lý do', dataIndex: 'reason' },
        { title: 'Người lập', dataIndex: 'createdBy' },
      ]}
    />
  );

  const docDetails = selectedDoc?.details || [];

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16, flexWrap: 'wrap', gap: 8 }}>
        <Title level={4} style={{ margin: 0 }}>Quản lý Hoàn trả hàng (Sales / Purchase Return)</Title>
        <Space wrap>
          <Input.Search
            placeholder="Tìm mã phiếu, đối tác..."
            value={search}
            onChange={(e) => { setSearch(e.target.value); if (!e.target.value) { setPage(1); setAppliedSearch(''); } }}
            onSearch={(v) => { setPage(1); setAppliedSearch(v.trim()); }}
            style={{ width: 220 }}
            allowClear
          />
          <Button type="primary" icon={<PlusOutlined />} onClick={() => openModal('SalesReturn')}>Khách trả hàng</Button>
          <Button icon={<PlusOutlined />} onClick={() => openModal('PurchaseReturn')}>Trả hàng NCC</Button>
        </Space>
      </div>

      <Tabs
        activeKey={activeTab}
        onChange={(k) => { setActiveTab(k); setPage(1); }}
        items={[
          { key: 'SalesReturn', label: 'Khách hàng trả lại', children: renderTable() },
          { key: 'PurchaseReturn', label: 'Trả hàng Nhà cung cấp', children: renderTable() },
        ]}
      />

      <Modal
        title={modal.type === 'SalesReturn' ? 'Lập Phiếu Khách Hàng Trả Lại' : 'Lập Phiếu Trả Hàng Nhà Cung Cấp'}
        open={modal.open}
        onCancel={() => setModal({ ...modal, open: false })}
        onOk={() => form.submit()}
        width={780}
        okText="Xác nhận hoàn trả"
        cancelText="Hủy"
      >
        <Form form={form} layout="vertical" onFinish={handleSubmit}>
          {modal.type === 'SalesReturn' ? (
            <Form.Item name="stockOutId" label="Chọn phiếu xuất bán" rules={[{ required: true }]}>
              <Select
                showSearch
                optionFilterProp="label"
                placeholder="Chọn phiếu xuất"
                options={stockOuts.map((s) => ({ value: s.id, label: `${s.code} - ${s.customerName} (${dayjs(s.exportDate).format('DD/MM/YYYY')})` }))}
                onChange={(id) => setSelectedDoc(stockOuts.find((s) => s.id === id))}
              />
            </Form.Item>
          ) : (
            <Form.Item name="stockInId" label="Chọn phiếu nhập kho" rules={[{ required: true }]}>
              <Select
                showSearch
                optionFilterProp="label"
                placeholder="Chọn phiếu nhập"
                options={stockIns.map((s) => ({ value: s.id, label: `${s.code} - ${s.supplierName} (${dayjs(s.importDate).format('DD/MM/YYYY')})` }))}
                onChange={(id) => setSelectedDoc(stockIns.find((s) => s.id === id))}
              />
            </Form.Item>
          )}

          <Form.Item name="reason" label="Lý do hoàn trả"><Input placeholder="Hàng lỗi, rách bao bì, giao nhầm..." /></Form.Item>

          <Form.List name="details">
            {(fields, { add, remove }) => (
              <>
                {fields.map(({ key, name, ...restField }) => (
                  <Space key={key} style={{ display: 'flex', marginBottom: 8 }} align="baseline">
                    <Form.Item {...restField} name={[name, 'inventoryBatchId']} rules={[{ required: true, message: 'Chọn lô hàng' }]} style={{ width: 420 }}>
                      <Select
                        placeholder={selectedDoc ? 'Chọn lô hàng cần trả' : 'Chọn phiếu chứng từ trước'}
                        disabled={!selectedDoc}
                        options={docDetails.map((d) => ({
                          value: d.inventoryBatchId || d.id, // Note: need inventoryBatchId from API
                          label: `${d.productName} | Lô: ${d.batchCode} | SL gốc: ${d.quantity}`,
                        }))}
                      />
                    </Form.Item>
                    <Form.Item {...restField} name={[name, 'quantity']} rules={[{ required: true }]}>
                      <InputNumber min={1} placeholder="SL trả" style={{ width: 100 }} />
                    </Form.Item>
                    <Form.Item {...restField} name={[name, 'unitPrice']}>
                      <InputNumber min={0} placeholder="Đơn giá hoàn" style={{ width: 140 }} />
                    </Form.Item>
                    {fields.length > 1 && <Button danger icon={<DeleteOutlined />} onClick={() => remove(name)} />}
                  </Space>
                ))}
                <Button type="dashed" onClick={() => add({ quantity: 1, unitPrice: 0 })} block icon={<PlusOutlined />}>Thêm dòng trả</Button>
              </>
            )}
          </Form.List>
        </Form>
      </Modal>
    </div>
  );
}
