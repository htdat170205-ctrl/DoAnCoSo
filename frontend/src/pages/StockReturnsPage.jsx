import { useEffect, useMemo, useState } from 'react';
import { Tabs, Table, Button, Modal, Form, Select, InputNumber, Input, Space, Tag, Alert, Radio, DatePicker, Switch, Divider, message, Typography } from 'antd';
import { PlusOutlined, DollarOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination, formatCurrency } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { SEARCHABLE_SELECT_PROPS, CURRENCY_INPUT_PROPS, matchesSearch, preventTableEnterSubmit } from '../utils/search';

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

  // Keyed by inventoryBatchId so search/paging preserves entered return quantities
  const [entries, setEntries] = useState({});
  const [itemSearch, setItemSearch] = useState('');
  const [onlySelected, setOnlySelected] = useState(false);
  const [tablePage, setTablePage] = useState(1);
  const [tablePageSize, setTablePageSize] = useState(5);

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

  const updateEntry = (batchId, patch) => {
    setEntries((prev) => ({
      ...prev,
      [batchId]: { ...(prev[batchId] || {}), ...patch },
    }));
  };

  const openModal = (type) => {
    setModal({ open: true, type });
    setSelectedDoc(null);
    setEntries({});
    setItemSearch('');
    setOnlySelected(false);
    setTablePage(1);
    form.resetFields();
    form.setFieldsValue({ refundMode: 'pending', refundMethod: 'Cash' });
  };

  const openRefundModal = (record) => {
    setRefundTarget(record);
    refundForm.resetFields();
    refundForm.setFieldsValue({ paymentMethod: 'Cash', refundDate: dayjs(), note: '' });
  };

  const docDetails = selectedDoc?.details || [];

  const selectedLines = useMemo(() => {
    return docDetails
      .map((d) => ({ detail: d, entry: entries[d.inventoryBatchId] }))
      .filter(({ entry }) => entry && Number(entry.quantity) > 0);
  }, [docDetails, entries]);

  const filteredDocDetails = useMemo(() => {
    return docDetails.filter((d) => {
      if (onlySelected && !(entries[d.inventoryBatchId] && Number(entries[d.inventoryBatchId].quantity) > 0)) return false;
      if (!itemSearch.trim()) return true;
      return matchesSearch(`${d.productSku || ''} ${d.productName} ${d.batchCode}`, itemSearch);
    });
  }, [docDetails, entries, onlySelected, itemSearch]);

  const estimatedReturnTotal = useMemo(() => {
    return selectedLines.reduce((sum, { detail, entry }) => {
      const origPrice = modal.type === 'SalesReturn' ? detail.unitPrice : detail.importPrice;
      const price = entry.unitPrice != null ? Number(entry.unitPrice) : Number(origPrice || 0);
      return sum + Number(entry.quantity || 0) * price;
    }, 0);
  }, [selectedLines, modal.type]);

  const selectedRemainingDebt = Number(selectedDoc?.remainingDebt || 0);
  const selectedMaxRefundable = Math.max(0, Number(selectedDoc?.paidAmount || 0) - Number(selectedDoc?.refundedAmount || 0));
  const estimatedExcessRefund = Math.max(0, estimatedReturnTotal - selectedRemainingDebt);

  const handleSubmit = async (values) => {
    try {
      if (selectedLines.length === 0) {
        message.error('Vui lòng nhập số lượng trả (> 0) cho ít nhất 1 lô hàng.');
        return;
      }
      const details = selectedLines.map(({ detail, entry }) => {
        const origPrice = modal.type === 'SalesReturn' ? detail.unitPrice : detail.importPrice;
        return {
          inventoryBatchId: detail.inventoryBatchId,
          quantity: Number(entry.quantity),
          unitPrice: entry.unitPrice != null ? Number(entry.unitPrice) : Number(origPrice || 0),
        };
      });
      const payload = {
        reason: values.reason,
        details,
        allowRefund: estimatedExcessRefund > 0 && (values.refundMode === 'pending' || values.refundMode === 'immediate'),
        refundMethod: estimatedExcessRefund > 0 && values.refundMode === 'immediate' ? (values.refundMethod || 'Cash') : null,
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
      setEntries({});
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
        width={980}
        okText={`Xác nhận hoàn trả (${selectedLines.length} lô)`}
        cancelText="Hủy"
      >
        <Form form={form} layout="vertical" onFinish={handleSubmit}>
          {modal.type === 'SalesReturn' ? (
            <Form.Item name="stockOutId" label="Chọn phiếu xuất bán" rules={[{ required: true, message: 'Chọn phiếu xuất bán' }]}>
              <Select
                {...SEARCHABLE_SELECT_PROPS}
                placeholder="Tìm và chọn phiếu xuất"
                options={stockOuts.map((s) => ({ value: s.id, label: `${s.code} - ${s.customerName} (${dayjs(s.exportDate).format('DD/MM/YYYY')})` }))}
                onChange={(id) => {
                  const doc = stockOuts.find((s) => s.id === id);
                  setSelectedDoc(doc || null);
                  setEntries({});
                  setTablePage(1);
                }}
              />
            </Form.Item>
          ) : (
            <Form.Item name="stockInId" label="Chọn phiếu nhập kho" rules={[{ required: true, message: 'Chọn phiếu nhập kho' }]}>
              <Select
                {...SEARCHABLE_SELECT_PROPS}
                placeholder="Tìm và chọn phiếu nhập"
                options={stockIns.map((s) => ({ value: s.id, label: `${s.code} - ${s.supplierName} (${dayjs(s.importDate).format('DD/MM/YYYY')})` }))}
                onChange={(id) => {
                  const doc = stockIns.find((s) => s.id === id);
                  setSelectedDoc(doc || null);
                  setEntries({});
                  setTablePage(1);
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

          <Divider orientation="left" style={{ margin: '8px 0 12px' }}>Bảng lô hàng hoàn trả (chỉ lưu dòng SL trả &gt; 0)</Divider>

          {!selectedDoc ? (
            <Alert type="info" showIcon message="Vui lòng chọn chứng từ gốc trước để hiển thị danh sách lô hàng." style={{ marginBottom: 12 }} />
          ) : (
            <div onKeyDown={preventTableEnterSubmit}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 10, flexWrap: 'wrap', gap: 8 }}>
                <Space wrap>
                  <Input.Search
                    placeholder="Tìm theo sản phẩm, mã lô..."
                    value={itemSearch}
                    onChange={(e) => { setItemSearch(e.target.value); setTablePage(1); }}
                    style={{ width: 260 }}
                    allowClear
                  />
                  <Space size={6}>
                    <Switch checked={onlySelected} onChange={(v) => { setOnlySelected(v); setTablePage(1); }} />
                    <span>Chỉ xem dòng đã nhập ({selectedLines.length})</span>
                  </Space>
                  <Button
                    size="small"
                    onClick={() => {
                      const next = {};
                      for (const d of docDetails) {
                        const origPrice = modal.type === 'SalesReturn' ? d.unitPrice : d.importPrice;
                        next[d.inventoryBatchId] = { quantity: d.quantity, unitPrice: origPrice };
                      }
                      setEntries(next);
                    }}
                  >
                    Điền trả toàn bộ
                  </Button>
                </Space>
                <Tag color="volcano">Tổng tiền trả: <b>{formatCurrency(estimatedReturnTotal)}</b></Tag>
              </div>

              <Table
                dataSource={filteredDocDetails}
                rowKey="inventoryBatchId"
                size="small"
                pagination={{
                  current: tablePage,
                  pageSize: tablePageSize,
                  showSizeChanger: true,
                  pageSizeOptions: ['5', '10', '20'],
                  onChange: (p, ps) => { setTablePage(p); setTablePageSize(ps); },
                }}
                columns={[
                  { title: 'SKU', dataIndex: 'productSku', width: 85 },
                  { title: 'Sản phẩm', dataIndex: 'productName' },
                  { title: 'Mã lô', dataIndex: 'batchCode', width: 155 },
                  { title: 'SL gốc', dataIndex: 'quantity', align: 'right', width: 80 },
                  {
                    title: 'Đơn giá gốc',
                    align: 'right',
                    width: 115,
                    render: (_, d) => formatCurrency(modal.type === 'SalesReturn' ? d.unitPrice : d.importPrice),
                  },
                  {
                    title: 'SL trả',
                    width: 95,
                    render: (_, d) => {
                      const origPrice = modal.type === 'SalesReturn' ? d.unitPrice : d.importPrice;
                      return (
                        <InputNumber
                          size="small"
                          min={0}
                          max={d.quantity}
                          style={{ width: '100%' }}
                          placeholder="0"
                          value={entries[d.inventoryBatchId]?.quantity ?? null}
                          onChange={(v) => updateEntry(d.inventoryBatchId, {
                            quantity: v,
                            unitPrice: entries[d.inventoryBatchId]?.unitPrice ?? origPrice,
                          })}
                        />
                      );
                    },
                  },
                  {
                    title: 'Đơn giá trả (VNĐ)',
                    width: 135,
                    render: (_, d) => {
                      const origPrice = modal.type === 'SalesReturn' ? d.unitPrice : d.importPrice;
                      return (
                        <InputNumber
                          {...CURRENCY_INPUT_PROPS}
                          size="small"
                          min={0}
                          style={{ width: '100%' }}
                          value={entries[d.inventoryBatchId]?.unitPrice ?? origPrice}
                          onChange={(v) => updateEntry(d.inventoryBatchId, { unitPrice: v })}
                        />
                      );
                    },
                  },
                  {
                    title: 'Thành tiền',
                    align: 'right',
                    width: 115,
                    render: (_, d) => {
                      const e = entries[d.inventoryBatchId];
                      const origPrice = modal.type === 'SalesReturn' ? d.unitPrice : d.importPrice;
                      const amt = Number(e?.quantity || 0) * Number(e?.unitPrice ?? origPrice ?? 0);
                      return amt > 0 ? <b>{formatCurrency(amt)}</b> : '—';
                    },
                  },
                ]}
              />
            </div>
          )}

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
                    <Select {...SEARCHABLE_SELECT_PROPS} options={[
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
              <Select {...SEARCHABLE_SELECT_PROPS} options={[
                { value: 'Cash', label: 'Tiền mặt' },
                { value: 'BankTransfer', label: 'Chuyển khoản' },
              ]} />
            </Form.Item>
            <Form.Item name="refundDate" label="Ngày hoàn tiền">
              <DatePicker showTime format="DD/MM/YYYY HH:mm" style={{ width: '100%' }} />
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
