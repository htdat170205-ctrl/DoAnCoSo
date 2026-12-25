import { useEffect, useState } from 'react';
import { Tabs, Table, Button, Modal, Form, Select, InputNumber, Input, Space, Tag, Alert, Radio, DatePicker, message, Typography } from 'antd';
import { PlusOutlined, DeleteOutlined, DollarOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination, formatCurrency } from '../api/client';
import { useAuth } from '../context/AuthContext';

const { Title } = Typography;

const refundStatusMap = {
  None: { color: 'default', label: 'Không hoàn tiền' },
  Pending: { color: 'orange', label: 'Chờ hoàn tiền' },
  Refunded: { color: 'green', label: 'Đã hoàn tiền' },
};

export default function StockReturnsPage() {
  const { hasRole } = useAuth();
  const canCreateReturn = hasRole('Admin', 'Warehouse');
  const canRefund = hasRole('Admin', 'Accountant');
  const canImmediateRefund = hasRole('Admin');

  const [activeTab, setActiveTab] = useState('SalesReturn');
  const [returns, setReturns] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(DEFAULT_PAGE_SIZE);
  const [search, setSearch] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');

  const [refunds, setRefunds] = useState([]);
  const [refundTotal, setRefundTotal] = useState(0);
  const [refundPage, setRefundPage] = useState(1);
  const [refundPageSize, setRefundPageSize] = useState(DEFAULT_PAGE_SIZE);

  const [stockOuts, setStockOuts] = useState([]);
  const [stockIns, setStockIns] = useState([]);
  const [modal, setModal] = useState({ open: false, type: 'SalesReturn' });
  const [selectedDoc, setSelectedDoc] = useState(null);
  const [refundTarget, setRefundTarget] = useState(null);
  const [form] = Form.useForm();
  const [refundForm] = Form.useForm();

  const watchedDetails = Form.useWatch('details', form) || [];
  const watchedRefundMode = Form.useWatch('refundMode', form) || 'none';

  const loadOptions = async () => {
    const [soRes, siRes] = await Promise.all([
      client.get('/stockouts/options'),
      client.get('/stockins/options'),
    ]);
    setStockOuts(soRes.data);
    setStockIns(siRes.data);
  };

  const loadList = async () => {
    if (activeTab === 'Refunds') {
      const { data } = await client.get('/stockreturns/refunds', {
        params: { search: appliedSearch || undefined, page: refundPage, pageSize: refundPageSize },
      });
      setRefunds(data.items);
      setRefundTotal(data.totalCount);
    } else {
      const { data } = await client.get('/stockreturns', {
        params: { returnType: activeTab, search: appliedSearch || undefined, page, pageSize },
      });
      setReturns(data.items);
      setTotalCount(data.totalCount);
    }
  };

  const loadData = async () => {
    await Promise.all([loadList(), loadOptions()]);
  };

  useEffect(() => { loadOptions(); }, []);
  useEffect(() => { loadList(); }, [activeTab, page, pageSize, refundPage, refundPageSize, appliedSearch]);

  const openModal = (type) => {
    setModal({ open: true, type });
    setSelectedDoc(null);
    form.resetFields();
    form.setFieldsValue({ details: [{ quantity: 1, unitPrice: 0 }], refundMode: 'none', refundMethod: 'Cash' });
  };

  const openRefundModal = (record) => {
    setRefundTarget(record);
    refundForm.resetFields();
    refundForm.setFieldsValue({ paymentMethod: 'Cash', refundDate: dayjs(), note: '' });
  };

  const handleSubmit = async (values) => {
    try {
      const payload = {
        reason: values.reason,
        details: values.details,
        allowRefund: values.refundMode === 'pending' || values.refundMode === 'immediate',
        refundMethod: values.refundMode === 'immediate' ? (values.refundMethod || 'Cash') : null,
        refundNote: values.refundNote || null,
      };
      if (modal.type === 'SalesReturn') {
        payload.stockOutId = values.stockOutId;
        await client.post('/stockreturns/sales-return', payload);
      } else {
        payload.stockInId = values.stockInId;
        await client.post('/stockreturns/purchase-return', payload);
      }
      message.success('Lập phiếu hoàn trả thành công!');
      setModal({ ...modal, open: false });
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi hoàn trả hàng');
    }
  };

  const handleCreateRefund = async (values) => {
    if (!refundTarget) return;
    try {
      const { data } = await client.post(`/stockreturns/${refundTarget.id}/refund`, {
        paymentMethod: values.paymentMethod,
        refundDate: values.refundDate ? values.refundDate.toISOString() : null,
        note: values.note,
      });
      message.success(`Đã lập phiếu hoàn tiền ${data.code} (${formatCurrency(data.amount)})!`);
      setRefundTarget(null);
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi lập phiếu hoàn tiền');
    }
  };

  const docDetails = selectedDoc?.details || [];
  const estimatedReturnTotal = watchedDetails.reduce((sum, line) => {
    const qty = Number(line?.quantity || 0);
    const orig = docDetails.find((d) => d.inventoryBatchId === line?.inventoryBatchId);
    const origPrice = modal.type === 'SalesReturn' ? orig?.unitPrice : orig?.importPrice;
    const price = Number(line?.unitPrice || origPrice || 0);
    return sum + qty * price;
  }, 0);
  const selectedRemainingDebt = Number(selectedDoc?.remainingDebt || 0);
  const selectedMaxRefundable = Math.max(0, Number(selectedDoc?.paidAmount || 0) - Number(selectedDoc?.refundedAmount || 0));
  const estimatedExcessRefund = Math.max(0, estimatedReturnTotal - selectedRemainingDebt);

  const renderReturnsTable = () => (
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
        { title: 'Tổng trả', dataIndex: 'totalAmount', align: 'right', render: (v) => <Tag color="volcano">{formatCurrency(v)}</Tag> },
        { title: 'Cấn trừ nợ', dataIndex: 'debtReductionAmount', align: 'right', render: formatCurrency },
        { title: 'Tiền hoàn', dataIndex: 'refundAmount', align: 'right', render: (v) => v > 0 ? <b>{formatCurrency(v)}</b> : '-' },
        {
          title: 'Hoàn tiền',
          dataIndex: 'refundStatus',
          render: (s, r) => {
            const info = refundStatusMap[s] || { color: 'default', label: s };
            return (
              <Space direction="vertical" size={0}>
                <Tag color={info.color}>{info.label}</Tag>
                {r.refundCode && <span style={{ fontSize: 12, color: '#666' }}>{r.refundCode}</span>}
              </Space>
            );
          },
        },
        { title: 'Lý do', dataIndex: 'reason' },
        { title: 'Người lập', dataIndex: 'createdBy' },
        ...(canRefund ? [{
          title: 'Thao tác',
          width: 120,
          render: (_, r) => r.refundStatus === 'Pending' && r.refundAmount > 0 ? (
            <Button size="small" type="primary" icon={<DollarOutlined />} onClick={() => openRefundModal(r)}>
              Hoàn tiền
            </Button>
          ) : null,
        }] : []),
      ]}
    />
  );

  const renderRefundsTable = () => (
    <Table
      dataSource={refunds}
      rowKey="id"
      pagination={buildTablePagination(refundPage, refundPageSize, refundTotal, (p, ps) => { setRefundPage(p); setRefundPageSize(ps); })}
      columns={[
        { title: 'Mã phiếu hoàn', dataIndex: 'code', width: 175 },
        { title: 'Ngày hoàn', dataIndex: 'refundDate', render: (v) => dayjs(v).format('DD/MM/YYYY HH:mm') },
        {
          title: 'Loại',
          dataIndex: 'targetType',
          render: (t) => <Tag color={t === 'Customer' ? 'volcano' : 'green'}>{t === 'Customer' ? 'Hoàn cho KH' : 'Nhận hoàn từ NCC'}</Tag>,
        },
        { title: 'Phiếu trả', dataIndex: 'stockReturnCode', width: 165 },
        { title: 'Phiếu gốc', dataIndex: 'invoiceCode', width: 155 },
        { title: 'Đối tác', dataIndex: 'partnerName' },
        { title: 'Số tiền hoàn', dataIndex: 'amount', align: 'right', render: (v) => <b>{formatCurrency(v)}</b> },
        { title: 'Phương thức', dataIndex: 'paymentMethod', render: (m) => m === 'BankTransfer' ? 'Chuyển khoản' : 'Tiền mặt' },
        { title: 'Ghi chú', dataIndex: 'note' },
        { title: 'Người lập', dataIndex: 'createdBy' },
      ]}
    />
  );

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16, flexWrap: 'wrap', gap: 8 }}>
        <Title level={4} style={{ margin: 0 }}>Quản lý Hoàn trả hàng & Hoàn tiền</Title>
        <Space wrap>
          <Input.Search
            placeholder="Tìm mã phiếu, đối tác..."
            value={search}
            onChange={(e) => { setSearch(e.target.value); if (!e.target.value) { setPage(1); setRefundPage(1); setAppliedSearch(''); } }}
            onSearch={(v) => { setPage(1); setRefundPage(1); setAppliedSearch(v.trim()); }}
            style={{ width: 220 }}
            allowClear
          />
          {canCreateReturn && (
            <>
              <Button type="primary" icon={<PlusOutlined />} onClick={() => openModal('SalesReturn')}>Khách trả hàng</Button>
              <Button icon={<PlusOutlined />} onClick={() => openModal('PurchaseReturn')}>Trả hàng NCC</Button>
            </>
          )}
        </Space>
      </div>

      <Tabs
        activeKey={activeTab}
        onChange={(k) => { setActiveTab(k); setPage(1); setRefundPage(1); }}
        items={[
          { key: 'SalesReturn', label: 'Khách hàng trả lại', children: renderReturnsTable() },
          { key: 'PurchaseReturn', label: 'Trả hàng Nhà cung cấp', children: renderReturnsTable() },
          { key: 'Refunds', label: 'Phiếu hoàn tiền', children: renderRefundsTable() },
        ]}
      />

      <Modal
        title={modal.type === 'SalesReturn' ? 'Lập Phiếu Khách Hàng Trả Lại' : 'Lập Phiếu Trả Hàng Nhà Cung Cấp'}
        open={modal.open}
        onCancel={() => setModal({ ...modal, open: false })}
        onOk={() => form.submit()}
        width={820}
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
                onChange={(id) => {
                  const doc = stockOuts.find((s) => s.id === id);
                  setSelectedDoc(doc || null);
                  form.setFieldsValue({ details: [{ quantity: 1, unitPrice: 0 }] });
                }}
              />
            </Form.Item>
          ) : (
            <Form.Item name="stockInId" label="Chọn phiếu nhập kho" rules={[{ required: true }]}>
              <Select
                showSearch
                optionFilterProp="label"
                placeholder="Chọn phiếu nhập"
                options={stockIns.map((s) => ({ value: s.id, label: `${s.code} - ${s.supplierName} (${dayjs(s.importDate).format('DD/MM/YYYY')})` }))}
                onChange={(id) => {
                  const doc = stockIns.find((s) => s.id === id);
                  setSelectedDoc(doc || null);
                  form.setFieldsValue({ details: [{ quantity: 1, unitPrice: 0 }] });
                }}
              />
            </Form.Item>
          )}

          {selectedDoc && (
            <Alert
              type="info"
              style={{ marginBottom: 12 }}
              message={
                <Space wrap size="middle">
                  <span>Tổng phiếu: <b>{formatCurrency(selectedDoc.totalAmount)}</b></span>
                  <span>Đã thanh toán: <b>{formatCurrency(selectedDoc.paidAmount)}</b></span>
                  <span>Đã trả hàng: <b>{formatCurrency(selectedDoc.returnedAmount)}</b></span>
                  <span>Đã hoàn tiền: <b>{formatCurrency(selectedDoc.refundedAmount)}</b></span>
                  <span>Còn nợ: <b>{formatCurrency(selectedRemainingDebt)}</b></span>
                  <span>Có thể hoàn tối đa: <b>{formatCurrency(selectedMaxRefundable)}</b></span>
                </Space>
              }
            />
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
                          value: d.inventoryBatchId,
                          label: `${d.productName} | Lô: ${d.batchCode} | SL gốc: ${d.quantity} | Giá: ${formatCurrency(modal.type === 'SalesReturn' ? d.unitPrice : d.importPrice)}`,
                        }))}
                        onChange={(bid) => {
                          const detail = docDetails.find((d) => d.inventoryBatchId === bid);
                          if (detail) {
                            const price = modal.type === 'SalesReturn' ? detail.unitPrice : detail.importPrice;
                            form.setFieldValue(['details', name, 'unitPrice'], price);
                          }
                        }}
                      />
                    </Form.Item>
                    <Form.Item {...restField} name={[name, 'quantity']} rules={[{ required: true }]}>
                      <InputNumber min={0.01} placeholder="SL trả" style={{ width: 100 }} />
                    </Form.Item>
                    <Form.Item {...restField} name={[name, 'unitPrice']}>
                      <InputNumber min={0} placeholder="Đơn giá gốc" style={{ width: 140 }} />
                    </Form.Item>
                    {fields.length > 1 && <Button danger icon={<DeleteOutlined />} onClick={() => remove(name)} />}
                  </Space>
                ))}
                <Button type="dashed" onClick={() => add({ quantity: 1, unitPrice: 0 })} block icon={<PlusOutlined />}>Thêm dòng trả</Button>
              </>
            )}
          </Form.List>

          {selectedDoc && estimatedExcessRefund > 0 && (
            <div style={{ marginTop: 16, padding: 12, background: '#fff7e6', border: '1px solid #ffd591', borderRadius: 6 }}>
              <div style={{ marginBottom: 8 }}>
                Giá trị trả (<b>{formatCurrency(estimatedReturnTotal)}</b>) vượt số còn nợ (<b>{formatCurrency(selectedRemainingDebt)}</b>).
                Phần hoàn tiền dự kiến: <b style={{ color: '#cf1322' }}>{formatCurrency(estimatedExcessRefund)}</b> (tối đa {formatCurrency(selectedMaxRefundable)}).
              </div>
              <Form.Item name="refundMode" label="Xử lý phần tiền hoàn" style={{ marginBottom: 8 }}>
                <Radio.Group>
                  <Radio value="pending">Tạo phiếu trả chờ hoàn tiền (Kế toán / Admin hoàn sau)</Radio>
                  {canImmediateRefund && <Radio value="immediate">Lập phiếu hoàn tiền ngay</Radio>}
                </Radio.Group>
              </Form.Item>
              {watchedRefundMode === 'immediate' && canImmediateRefund && (
                <Space style={{ width: '100%' }} wrap>
                  <Form.Item name="refundMethod" label="Phương thức hoàn tiền" rules={[{ required: true }]} style={{ width: 200, marginBottom: 0 }}>
                    <Select options={[
                      { value: 'Cash', label: 'Tiền mặt' },
                      { value: 'BankTransfer', label: 'Chuyển khoản' },
                    ]} />
                  </Form.Item>
                  <Form.Item name="refundNote" label="Ghi chú phiếu hoàn tiền" style={{ width: 420, marginBottom: 0 }}>
                    <Input placeholder="Ghi chú hoàn tiền..." />
                  </Form.Item>
                </Space>
              )}
            </div>
          )}
        </Form>
      </Modal>

      <Modal
        title={`Lập phiếu hoàn tiền cho ${refundTarget?.code || ''}`}
        open={!!refundTarget}
        onCancel={() => setRefundTarget(null)}
        onOk={() => refundForm.submit()}
        okText="Xác nhận hoàn tiền"
        cancelText="Hủy"
      >
        {refundTarget && (
          <Form form={refundForm} layout="vertical" onFinish={handleCreateRefund}>
            <Alert
              type="info"
              style={{ marginBottom: 12 }}
              message={`Số tiền hoàn: ${formatCurrency(refundTarget.refundAmount)} (${refundTarget.returnType === 'SalesReturn' ? 'Hoàn trả cho KH' : 'Nhận hoàn từ NCC'} ${refundTarget.partnerName})`}
            />
            <Form.Item name="paymentMethod" label="Phương thức thanh toán" rules={[{ required: true }]}>
              <Select options={[
                { value: 'Cash', label: 'Tiền mặt' },
                { value: 'BankTransfer', label: 'Chuyển khoản' },
              ]} />
            </Form.Item>
            <Form.Item name="refundDate" label="Ngày hoàn tiền">
              <DatePicker showTime style={{ width: '100%' }} />
            </Form.Item>
            <Form.Item name="note" label="Ghi chú">
              <Input.TextArea rows={2} />
            </Form.Item>
          </Form>
        )}
      </Modal>
    </div>
  );
}
