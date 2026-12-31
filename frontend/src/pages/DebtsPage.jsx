import { useEffect, useState } from 'react';
import { Tabs, Table, Button, Modal, Form, InputNumber, Select, Input, Tag, Space, Drawer, Card, Row, Col, Statistic, Popconfirm, Tooltip, message, Typography, Divider } from 'antd';
import { DollarOutlined, FileTextOutlined, LockOutlined, UnlockOutlined, CheckOutlined, CloseOutlined, StopOutlined, PrinterOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination, formatCurrency } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { SEARCHABLE_SELECT_PROPS, CURRENCY_INPUT_PROPS } from '../utils/search';

const { Title } = Typography;

const PAYMENT_STATUS_META = {
  Pending: { color: 'gold', label: 'Chờ duyệt' },
  Approved: { color: 'green', label: 'Đã duyệt' },
  Rejected: { color: 'red', label: 'Đã từ chối' },
  Cancelled: { color: 'default', label: 'Đã hủy' },
};

export default function DebtsPage() {
  const { user, hasRole } = useAuth();
  const [summary, setSummary] = useState({ receivables: [], payables: [] });
  const [payments, setPayments] = useState([]);
  const [payTotal, setPayTotal] = useState(0);
  const [payPage, setPayPage] = useState(1);
  const [payPageSize, setPayPageSize] = useState(DEFAULT_PAGE_SIZE);
  const [paySearch, setPaySearch] = useState('');
  const [payAppliedSearch, setPayAppliedSearch] = useState('');
  const [payStatus, setPayStatus] = useState(undefined);
  const [aging, setAging] = useState({ rows: [], bucketSummary: [] });
  const [periods, setPeriods] = useState([]);
  const [payModal, setPayModal] = useState({ open: false, targetType: 'Customer', partner: null });
  const [reasonModal, setReasonModal] = useState({ open: false, mode: 'reject', payment: null });
  const [lockModal, setLockModal] = useState(false);
  const [ledgerDrawer, setLedgerDrawer] = useState({ open: false, data: null, targetType: 'Customer' });
  const [form] = Form.useForm();
  const [reasonForm] = Form.useForm();
  const [lockForm] = Form.useForm();

  const loadPayments = async () => {
    const { data } = await client.get('/debts/payments', {
      params: {
        status: payStatus || undefined,
        search: payAppliedSearch || undefined,
        page: payPage,
        pageSize: payPageSize,
      },
    });
    setPayments(data.items);
    setPayTotal(data.totalCount);
  };

  const loadSummaryData = async () => {
    const [sumRes, agingRes, periodRes] = await Promise.all([
      client.get('/debts/summary'),
      client.get('/debts/aging'),
      client.get('/debts/periods'),
    ]);
    setSummary(sumRes.data);
    setAging(agingRes.data);
    setPeriods(periodRes.data);
  };

  const loadData = async () => {
    await Promise.all([loadSummaryData(), loadPayments()]);
  };

  useEffect(() => { loadSummaryData(); }, []);
  useEffect(() => { loadPayments(); }, [payPage, payPageSize, payAppliedSearch, payStatus]);

  const openPayModal = (targetType, partner) => {
    setPayModal({ open: true, targetType, partner });
    form.setFieldsValue({ amount: partner.currentDebt, paymentMethod: 'Cash', note: '' });
  };

  const handlePay = async (values) => {
    try {
      const payload = {
        targetType: payModal.targetType,
        customerId: payModal.targetType === 'Customer' ? payModal.partner.id : null,
        supplierId: payModal.targetType === 'Supplier' ? payModal.partner.id : null,
        amount: values.amount,
        paymentMethod: values.paymentMethod,
        note: values.note,
      };
      await client.post('/debts/payments', payload);
      message.success('Đã lập phiếu thu/chi ở trạng thái chờ duyệt!');
      setPayModal({ ...payModal, open: false });
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi lập phiếu thanh toán');
    }
  };

  const handleApprovePayment = async (id) => {
    try {
      await client.post(`/debts/payments/${id}/approve`);
      message.success('Đã duyệt phiếu và cập nhật phân bổ công nợ!');
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi duyệt phiếu thu/chi');
    }
  };

  const openReasonModal = (mode, payment) => {
    reasonForm.resetFields();
    setReasonModal({ open: true, mode, payment });
  };

  const handleReasonSubmit = async (values) => {
    const { mode, payment } = reasonModal;
    try {
      const url = mode === 'reject'
        ? `/debts/payments/${payment.id}/reject`
        : `/debts/payments/${payment.id}/cancel`;
      const { data } = await client.post(url, { reason: values.reason });
      message.success(data.message || 'Đã cập nhật phiếu thu/chi.');
      setReasonModal({ open: false, mode: 'reject', payment: null });
      reasonForm.resetFields();
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Không thể xử lý phiếu thu/chi');
    }
  };

  const handlePrintPaymentPdf = async (id, code) => {
    try {
      const res = await client.get(`/debts/payments/${id}/pdf`, { responseType: 'blob' });
      const href = URL.createObjectURL(res.data);
      const a = document.createElement('a');
      a.href = href;
      a.download = `${code}.pdf`;
      a.click();
      URL.revokeObjectURL(href);
    } catch {
      message.error('Lỗi tải PDF phiếu thu/chi');
    }
  };

  const handleLockPeriod = async (values) => {
    try {
      const { data } = await client.post('/debts/periods/lock', values);
      message.success(data.message);
      setLockModal(false);
      lockForm.resetFields();
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi khóa kỳ kế toán');
    }
  };

  const handleUnlockPeriod = async (year, month) => {
    try {
      const { data } = await client.post('/debts/periods/unlock', { year, month });
      message.success(data.message);
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Lỗi mở khóa kỳ');
    }
  };

  const openLedger = async (targetType, partnerId) => {
    const { data } = await client.get('/debts/ledger', { params: { targetType, targetId: partnerId } });
    setLedgerDrawer({ open: true, data, targetType });
  };

  const buildColumns = (targetType) => [
    { title: 'Mã', dataIndex: 'code', width: 90 },
    { title: 'Tên đối tác', dataIndex: 'name' },
    { title: 'SĐT', dataIndex: 'phone', width: 120 },
    { title: 'Hạn mức nợ', dataIndex: 'debtLimit', align: 'right', render: formatCurrency },
    {
      title: 'Nợ hiện tại',
      dataIndex: 'currentDebt',
      align: 'right',
      render: (v) => <Tag color={v > 0 ? 'volcano' : 'green'}>{formatCurrency(v)}</Tag>,
    },
    {
      title: 'Cảnh báo quá hạn',
      render: (_, r) => r.overdueCount > 0
        ? <Tag color="red">{r.overdueCount} phiếu quá hạn ({formatCurrency(r.overdueAmount)})</Tag>
        : <Tag color="default">Không</Tag>,
    },
    {
      title: 'Thao tác',
      width: 220,
      render: (_, r) => (
        <Space>
          <Button size="small" icon={<FileTextOutlined />} onClick={() => openLedger(targetType, r.id)}>Sổ cái</Button>
          {r.currentDebt > 0 && (
            <Button size="small" type="primary" icon={<DollarOutlined />} onClick={() => openPayModal(targetType, r)}>
              Thanh toán
            </Button>
          )}
        </Space>
      ),
    },
  ];

  return (
    <div>
      <Title level={4}>Quản lý Công nợ, Sổ cái bất biến & Phân bổ</Title>
      <Tabs
        items={[
          {
            key: 'receivables',
            label: 'Công nợ Phải thu (KH)',
            children: <Table dataSource={summary.receivables} rowKey="id" columns={buildColumns('Customer')} />,
          },
          {
            key: 'payables',
            label: 'Công nợ Phải trả (NCC)',
            children: <Table dataSource={summary.payables} rowKey="id" columns={buildColumns('Supplier')} />,
          },
          {
            key: 'aging',
            label: 'Phân tích Tuổi nợ (Aging)',
            children: (
              <>
                <Row gutter={16} style={{ marginBottom: 16 }}>
                  {aging.bucketSummary?.map((b) => (
                    <Col xs={12} sm={6} key={b.bucket}>
                      <Card size="small">
                        <Statistic
                          title={`Quá hạn ${b.bucket} ngày (${b.count} phiếu)`}
                          value={b.totalBalance}
                          formatter={formatCurrency}
                          valueStyle={{ color: b.bucket === '>90' ? '#cf1322' : b.bucket === '61-90' ? '#fa541c' : '#1677ff', fontSize: 18 }}
                        />
                      </Card>
                    </Col>
                  ))}
                </Row>
                <Table
                  dataSource={aging.rows}
                  rowKey="invoiceCode"
                  columns={[
                    {
                      title: 'Loại',
                      dataIndex: 'targetType',
                      render: (t) => <Tag color={t === 'Customer' ? 'green' : 'blue'}>{t === 'Customer' ? 'Phải thu' : 'Phải trả'}</Tag>,
                    },
                    { title: 'Đối tác', dataIndex: 'partnerName' },
                    { title: 'Mã hóa đơn', dataIndex: 'invoiceCode' },
                    { title: 'Hạn TT', dataIndex: 'dueDate', render: (v) => v ? dayjs(v).format('DD/MM/YYYY') : '-' },
                    { title: 'Số ngày quá hạn', dataIndex: 'overdueDays', align: 'right' },
                    {
                      title: 'Nhóm tuổi nợ',
                      dataIndex: 'agingBucket',
                      render: (b) => <Tag color={b === '>90' ? 'red' : b === '61-90' ? 'volcano' : b === '31-60' ? 'orange' : 'blue'}>{b} ngày</Tag>,
                    },
                    { title: 'Số dư còn nợ', dataIndex: 'balance', align: 'right', render: formatCurrency },
                  ]}
                />
              </>
            ),
          },
          {
            key: 'payments',
            label: 'Phiếu thu / Chi & Phân bổ',
            children: (
              <>
                <Space style={{ marginBottom: 12 }} wrap>
                  <Input.Search
                    placeholder="Tìm mã phiếu, đối tác, ghi chú, lý do..."
                    value={paySearch}
                    onChange={(e) => { setPaySearch(e.target.value); if (!e.target.value) { setPayPage(1); setPayAppliedSearch(''); } }}
                    onSearch={(v) => { setPayPage(1); setPayAppliedSearch(v.trim()); }}
                    style={{ width: 280 }}
                    allowClear
                  />
                  <Select
                    {...SEARCHABLE_SELECT_PROPS}
                    placeholder="Tất cả trạng thái"
                    allowClear
                    style={{ width: 170 }}
                    value={payStatus}
                    onChange={(v) => { setPayPage(1); setPayStatus(v); }}
                    options={[
                      { value: 'Pending', label: 'Chờ duyệt' },
                      { value: 'Approved', label: 'Đã duyệt' },
                      { value: 'Rejected', label: 'Đã từ chối' },
                      { value: 'Cancelled', label: 'Đã hủy' },
                    ]}
                  />
                </Space>
                <Table
                  dataSource={payments}
                  rowKey="id"
                  pagination={buildTablePagination(payPage, payPageSize, payTotal, (p, ps) => { setPayPage(p); setPayPageSize(ps); })}
                  columns={[
                    { title: 'Mã phiếu', dataIndex: 'code', width: 165 },
                    { title: 'Ngày', dataIndex: 'paymentDate', width: 130, render: (v) => dayjs(v).format('DD/MM/YYYY HH:mm') },
                    {
                      title: 'Loại',
                      dataIndex: 'targetType',
                      width: 90,
                      render: (t) => <Tag color={t === 'Customer' ? 'green' : 'blue'}>{t === 'Customer' ? 'Thu KH' : 'Trả NCC'}</Tag>,
                    },
                    {
                      title: 'Trạng thái',
                      dataIndex: 'status',
                      width: 110,
                      render: (s) => {
                        const meta = PAYMENT_STATUS_META[s] || { color: 'default', label: s };
                        return <Tag color={meta.color}>{meta.label}</Tag>;
                      },
                    },
                    { title: 'Đối tác', dataIndex: 'partnerName' },
                    { title: 'Số tiền', dataIndex: 'amount', align: 'right', render: formatCurrency },
                    {
                      title: 'Phân bổ hóa đơn (FIFO)',
                      render: (_, r) => (
                        <Space size={4} wrap>
                          {r.allocations?.length > 0
                            ? r.allocations.map((a, i) => (
                              <Tag key={i} color="geekblue">{a.invoiceCode}: {formatCurrency(a.amount)}</Tag>
                            ))
                            : <span style={{ color: '#999' }}>—</span>}
                        </Space>
                      ),
                    },
                    {
                      title: 'Người lập / Xử lý',
                      render: (_, r) => (
                        <div style={{ fontSize: 12 }}>
                          <div>Lập: {r.createdBy}</div>
                          {r.approvedBy && <div style={{ color: '#389e0d' }}>Duyệt: {r.approvedBy}</div>}
                          {r.rejectedBy && <div style={{ color: '#cf1322' }}>Từ chối: {r.rejectedBy}</div>}
                          {r.cancelledBy && <div style={{ color: '#595959' }}>Hủy: {r.cancelledBy}</div>}
                        </div>
                      ),
                    },
                    {
                      title: 'Ghi chú / Lý do',
                      render: (_, r) => (
                        <div style={{ fontSize: 12 }}>
                          {r.note && <div>{r.note}</div>}
                          {r.rejectionReason && <div style={{ color: '#cf1322' }}>Lý do từ chối: {r.rejectionReason}</div>}
                          {r.cancellationReason && <div style={{ color: '#595959' }}>Lý do hủy: {r.cancellationReason}</div>}
                        </div>
                      ),
                    },
                    {
                      title: 'Thao tác',
                      width: 190,
                      render: (_, r) => {
                        const isSelfCreatedPending = hasRole('Admin') && r.status === 'Pending' && user?.id === r.createdByUserId;
                        const canReview = hasRole('Admin') && r.status === 'Pending' && user?.id !== r.createdByUserId;
                        const canCancel = hasRole('Admin') && r.status === 'Approved';
                        return (
                          <Space size={4} wrap>
                            <Button size="small" icon={<PrinterOutlined />} title="In phiếu PDF" onClick={() => handlePrintPaymentPdf(r.id, r.code)} />
                            {canReview && (
                              <>
                                <Popconfirm title={`Duyệt phiếu ${r.code} và trừ công nợ?`} onConfirm={() => handleApprovePayment(r.id)}>
                                  <Button size="small" type="primary" icon={<CheckOutlined />} title="Duyệt phiếu" />
                                </Popconfirm>
                                <Button size="small" danger icon={<CloseOutlined />} title="Từ chối phiếu" onClick={() => openReasonModal('reject', r)} />
                              </>
                            )}
                            {isSelfCreatedPending && (
                              <Tooltip title="Cần Admin khác duyệt (nguyên tắc 4 mắt: người lập phiếu không thể tự duyệt)">
                                <Space size={4}>
                                  <Button size="small" type="primary" icon={<CheckOutlined />} disabled />
                                  <Button size="small" danger icon={<CloseOutlined />} disabled />
                                </Space>
                              </Tooltip>
                            )}
                            {canCancel && (
                              <Button size="small" danger icon={<StopOutlined />} title="Hủy phiếu đã duyệt" onClick={() => openReasonModal('cancel', r)} />
                            )}
                          </Space>
                        );
                      },
                    },
                  ]}
                />
              </>
            ),
          },
          {
            key: 'periods',
            label: 'Khóa kỳ kế toán',
            children: (
              <>
                <Button type="primary" icon={<LockOutlined />} style={{ marginBottom: 12 }} onClick={() => {
                  lockForm.setFieldsValue({ year: dayjs().year(), month: dayjs().month() + 1 });
                  setLockModal(true);
                }}>Khóa kỳ kế toán</Button>
                <Table
                  dataSource={periods}
                  rowKey="id"
                  columns={[
                    { title: 'Kỳ kế toán', dataIndex: 'periodKey', width: 130 },
                    {
                      title: 'Trạng thái',
                      dataIndex: 'isLocked',
                      render: (v) => <Tag color={v ? 'red' : 'green'}>{v ? 'Đã khóa' : 'Đang mở'}</Tag>,
                    },
                    { title: 'Ngày khóa', dataIndex: 'lockedAt', render: (v) => v ? dayjs(v).format('DD/MM/YYYY HH:mm') : '-' },
                    { title: 'Người khóa', dataIndex: 'lockedBy' },
                    { title: 'Ghi chú', dataIndex: 'note' },
                    ...(hasRole('Admin') ? [{
                      title: 'Thao tác',
                      render: (_, r) => r.isLocked && (
                        <Popconfirm title={`Mở khóa kỳ ${r.periodKey}?`} onConfirm={() => handleUnlockPeriod(r.year, r.month)}>
                          <Button size="small" icon={<UnlockOutlined />}>Mở khóa</Button>
                        </Popconfirm>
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
        title={`Lập phiếu thanh toán (Chờ duyệt) - ${payModal.partner?.name || ''}`}
        open={payModal.open}
        onCancel={() => setPayModal({ ...payModal, open: false })}
        onOk={() => form.submit()}
        okText="Gửi chờ duyệt"
        cancelText="Hủy"
      >
        <Form form={form} layout="vertical" onFinish={handlePay}>
          <div style={{ marginBottom: 12 }}>
            Nợ hiện tại: <b>{formatCurrency(payModal.partner?.currentDebt)}</b>
          </div>
          <Form.Item name="amount" label="Số tiền thanh toán (VNĐ)" rules={[{ required: true }]}>
            <InputNumber {...CURRENCY_INPUT_PROPS} min={1} max={payModal.partner?.currentDebt} style={{ width: '100%' }} />
          </Form.Item>
          <Form.Item name="paymentMethod" label="Phương thức" rules={[{ required: true }]}>
            <Select {...SEARCHABLE_SELECT_PROPS} options={[
              { value: 'Cash', label: 'Tiền mặt' },
              { value: 'BankTransfer', label: 'Chuyển khoản' },
            ]} />
          </Form.Item>
          <Form.Item name="note" label="Ghi chú"><Input.TextArea rows={2} /></Form.Item>
        </Form>
      </Modal>

      <Modal
        title={reasonModal.mode === 'reject'
          ? `Từ chối phiếu ${reasonModal.payment?.code || ''}`
          : `Hủy phiếu đã duyệt ${reasonModal.payment?.code || ''}`}
        open={reasonModal.open}
        onCancel={() => setReasonModal({ open: false, mode: 'reject', payment: null })}
        onOk={() => reasonForm.submit()}
        okText={reasonModal.mode === 'reject' ? 'Xác nhận từ chối' : 'Xác nhận hủy (Ghi bút toán đảo)'}
        okButtonProps={{ danger: true }}
        cancelText="Đóng"
      >
        <Form form={reasonForm} layout="vertical" onFinish={handleReasonSubmit}>
          <Form.Item
            name="reason"
            label={reasonModal.mode === 'reject' ? 'Lý do từ chối' : 'Lý do hủy phiếu'}
            rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập lý do' }]}
          >
            <Input.TextArea rows={3} placeholder="Nhập lý do bắt buộc..." />
          </Form.Item>
        </Form>
      </Modal>

      <Modal
        title="Khóa kỳ kế toán"
        open={lockModal}
        onCancel={() => setLockModal(false)}
        onOk={() => lockForm.submit()}
        okText="Khóa kỳ"
        cancelText="Hủy"
      >
        <Form form={lockForm} layout="vertical" onFinish={handleLockPeriod}>
          <Space>
            <Form.Item name="month" label="Tháng" rules={[{ required: true }]}>
              <InputNumber min={1} max={12} />
            </Form.Item>
            <Form.Item name="year" label="Năm" rules={[{ required: true }]}>
              <InputNumber min={2000} max={2100} />
            </Form.Item>
          </Space>
          <Form.Item name="note" label="Ghi chú chốt kỳ"><Input /></Form.Item>
        </Form>
      </Modal>

      <Drawer
        title={`Sổ cái công nợ bất biến: ${ledgerDrawer.data?.partner?.name || ''}`}
        open={ledgerDrawer.open}
        onClose={() => setLedgerDrawer({ ...ledgerDrawer, open: false })}
        width={880}
      >
        {ledgerDrawer.data && (
          <>
            <p>Số dư nợ hiện tại: <Tag color="volcano">{formatCurrency(ledgerDrawer.data.partner.currentDebt)}</Tag></p>
            <Divider orientation="left">Sổ cái bút toán đối ứng (Append-only Ledger)</Divider>
            <Table
              dataSource={ledgerDrawer.data.ledgerEntries || []}
              rowKey="id"
              size="small"
              pagination={false}
              columns={[
                { title: 'Ngày', dataIndex: 'entryDate', width: 130, render: (v) => dayjs(v).format('DD/MM/YYYY HH:mm') },
                { title: 'Loại bút toán', dataIndex: 'entryType', width: 150, render: (t) => <Tag>{t}</Tag> },
                { title: 'Chứng từ', dataIndex: 'referenceCode', width: 150 },
                { title: 'Ghi Nợ (+)', dataIndex: 'debitAmount', align: 'right', render: (v) => v > 0 ? <span style={{ color: '#cf1322' }}>{formatCurrency(v)}</span> : '-' },
                { title: 'Ghi Có (-)', dataIndex: 'creditAmount', align: 'right', render: (v) => v > 0 ? <span style={{ color: '#3f8600' }}>{formatCurrency(v)}</span> : '-' },
                { title: 'Số dư sau BT', dataIndex: 'balanceAfter', align: 'right', render: (v) => <b>{formatCurrency(v)}</b> },
                { title: 'Diễn giải', dataIndex: 'note' },
              ]}
            />
            <Divider orientation="left">Chi tiết hóa đơn & Phần còn nợ</Divider>
            <Table
              dataSource={ledgerDrawer.data.invoices}
              rowKey="id"
              size="small"
              pagination={false}
              columns={[
                { title: 'Mã phiếu', dataIndex: 'code' },
                { title: 'Ngày', dataIndex: 'date', render: (v) => dayjs(v).format('DD/MM/YYYY') },
                { title: 'Tổng tiền', dataIndex: 'totalAmount', align: 'right', render: formatCurrency },
                { title: 'Đã trả', dataIndex: 'paidAmount', align: 'right', render: formatCurrency },
                { title: 'Trả hàng', dataIndex: 'returnedAmount', align: 'right', render: formatCurrency },
                { title: 'Hoàn tiền', dataIndex: 'refundedAmount', align: 'right', render: formatCurrency },
                {
                  title: 'Còn nợ',
                  dataIndex: 'remainingDebt',
                  align: 'right',
                  render: (v, r) => <Tag color={r.isOverdue ? 'red' : v > 0 ? 'orange' : 'green'}>{formatCurrency(v)}</Tag>,
                },
              ]}
            />
            {ledgerDrawer.data.refunds?.length > 0 && (
              <>
                <Divider orientation="left">Phiếu hoàn tiền trả hàng</Divider>
                <Table
                  dataSource={ledgerDrawer.data.refunds}
                  rowKey="id"
                  size="small"
                  pagination={false}
                  columns={[
                    { title: 'Mã hoàn tiền', dataIndex: 'code' },
                    { title: 'Phiếu trả', dataIndex: 'stockReturnCode' },
                    { title: 'Ngày hoàn', dataIndex: 'refundDate', render: (v) => dayjs(v).format('DD/MM/YYYY HH:mm') },
                    { title: 'Số tiền', dataIndex: 'amount', align: 'right', render: formatCurrency },
                    { title: 'Phương thức', dataIndex: 'paymentMethod' },
                    { title: 'Ghi chú', dataIndex: 'note' },
                  ]}
                />
              </>
            )}
          </>
        )}
      </Drawer>
    </div>
  );
}
