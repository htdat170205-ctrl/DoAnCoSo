import { convertLines, unitFactor } from '../components/UnitSelector';
import PendingVouchers from '../components/PendingVouchers';
import { useEffect, useMemo, useRef, useState } from 'react';
import { Table, Button, Modal, Form, Select, InputNumber, DatePicker, Input, Space, Tag, Popconfirm, Switch, Descriptions, Tooltip, message, Typography, Divider } from 'antd';
import { PlusOutlined, DeleteOutlined, PrinterOutlined, StopOutlined, EyeOutlined, ThunderboltOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination, formatCurrency } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { SEARCHABLE_SELECT_PROPS, CURRENCY_INPUT_PROPS, matchesSearch, preventTableEnterSubmit } from '../utils/search';

const { Title } = Typography;

export default function StockInPage() {
  const { hasRole } = useAuth();
  const canCreate = hasRole('Admin', 'Warehouse');
  const canCancel = hasRole('Admin');
  const canRecordPayment = hasRole('Admin');
  const [draftVersion, setDraftVersion] = useState(0);
  const [list, setList] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(DEFAULT_PAGE_SIZE);
  const [search, setSearch] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');
  const [warehouses, setWarehouses] = useState([]);
  const [suppliers, setSuppliers] = useState([]);
  const [orders, setOrders] = useState([]);
  const [products, setProducts] = useState([]);
  const [conversions, setConversions] = useState([]);
  const [modalOpen, setModalOpen] = useState(false);
  const [detailModal, setDetailModal] = useState(null);
  const [form] = Form.useForm();
  const paidAmountWatch = Form.useWatch('paidAmount', form) || 0;

  // Keyed by rowKey ("p-{productId}" or "extra-{seq}") so search / pagination never discards entered rows
  // and a single StockIn voucher can hold multiple lots (different barcodes/expiry dates/prices) for the same product.
  const [entries, setEntries] = useState({});
  const [extraRows, setExtraRows] = useState([]);
  const extraSeqRef = useRef(0);
  const [productSearch, setProductSearch] = useState('');
  const [onlySelected, setOnlySelected] = useState(false);
  const [tablePage, setTablePage] = useState(1);
  const [tablePageSize, setTablePageSize] = useState(5);

  const loadOptions = async () => {
    const [wRes, sRes, pRes, convRes, orderRes] = await Promise.all([
      client.get('/warehouses/options'),
      client.get('/suppliers/options'),
      client.get('/products/options'),
      client.get('/purchaseorders/conversions'),
      client.get('/purchaseorders/options'),
    ]);
    setWarehouses(wRes.data);
    setSuppliers(sRes.data);
    setProducts(pRes.data);
    setConversions(convRes.data);
    setOrders(orderRes.data);
  };

  const loadList = async () => {
    const { data } = await client.get('/stockins', {
      params: { search: appliedSearch || undefined, page, pageSize },
    });
    setList(data.items);
    setTotalCount(data.totalCount);
  };

  const loadData = async () => {
    await Promise.all([loadList(), loadOptions()]);
  };

  useEffect(() => { loadOptions(); }, []);
  useEffect(() => { loadList(); }, [page, pageSize, appliedSearch]);

  const updateEntry = (rowKey, patch) => {
    setEntries((prev) => ({
      ...prev,
      [rowKey]: { ...(prev[rowKey] || {}), ...patch },
    }));
  };

  const addExtraLot = (productId) => {
    extraSeqRef.current += 1;
    const newKey = `extra-${extraSeqRef.current}`;
    setExtraRows((prev) => [...prev, { rowKey: newKey, productId }]);
    setEntries((prev) => {
      const base = prev[`p-${productId}`] || {};
      return {
        ...prev,
        [newKey]: {
          inputUnitId: base.inputUnitId,
          importPrice: base.importPrice ?? null,
          salePrice: base.salePrice ?? null,
          quantity: null,
          barcode: '',
          manufactureDate: null,
          expiryDate: null,
        },
      };
    });
  };

  const removeExtraLot = (rowKey) => {
    setExtraRows((prev) => prev.filter((r) => r.rowKey !== rowKey));
    setEntries((prev) => {
      const next = { ...prev };
      delete next[rowKey];
      return next;
    });
  };

  const changeEntryUnit = (rowKey, product, newUnitId) => {
    setEntries((prev) => {
      const cur = prev[rowKey] || {};
      const oldFactor = unitFactor(product.id, cur.inputUnitId, conversions);
      const newFactor = unitFactor(product.id, newUnitId, conversions);
      const next = { ...cur, inputUnitId: newUnitId };
      if (cur.importPrice != null) {
        next.importPrice = Math.round((cur.importPrice / oldFactor) * newFactor * 100) / 100;
      }
      if (cur.salePrice != null) {
        next.salePrice = Math.round((cur.salePrice / oldFactor) * newFactor * 100) / 100;
      }
      return { ...prev, [rowKey]: next };
    });
  };

  const tableRows = useMemo(() => {
    const extrasByProduct = {};
    for (const ex of extraRows) {
      if (!extrasByProduct[ex.productId]) extrasByProduct[ex.productId] = [];
      extrasByProduct[ex.productId].push(ex);
    }
    const rows = [];
    for (const p of products) {
      rows.push({ rowKey: `p-${p.id}`, product: p, isExtra: false, lotNumber: 1 });
      const extras = extrasByProduct[p.id] || [];
      extras.forEach((ex, idx) => {
        rows.push({ rowKey: ex.rowKey, product: p, isExtra: true, lotNumber: idx + 2 });
      });
    }
    return rows;
  }, [products, extraRows]);

  const selectedRows = useMemo(() => {
    return tableRows
      .map((row) => ({ ...row, entry: entries[row.rowKey] }))
      .filter(({ entry }) => entry && Number(entry.quantity) > 0);
  }, [tableRows, entries]);

  const filteredRows = useMemo(() => {
    return tableRows.filter((row) => {
      const p = row.product;
      if (onlySelected && !(entries[row.rowKey] && Number(entries[row.rowKey].quantity) > 0)) return false;
      if (!productSearch.trim()) return true;
      return matchesSearch(`${p.sku} ${p.name} ${p.unitName || ''}`, productSearch);
    });
  }, [tableRows, entries, onlySelected, productSearch]);

  const totalEstimatedAmount = useMemo(() => {
    return selectedRows.reduce((sum, { entry }) => sum + Number(entry.quantity || 0) * Number(entry.importPrice || 0), 0);
  }, [selectedRows]);

  const openCreateModal = () => {
    form.resetFields();
    form.setFieldsValue({ importDate: dayjs(), paidAmount: 0 });
    setEntries({});
    setExtraRows([]);
    setProductSearch('');
    setOnlySelected(false);
    setTablePage(1);
    setModalOpen(true);
  };

  const handleSelectPO = (id) => {
    setExtraRows([]);
    if (!id) {
      setEntries({});
      setOnlySelected(false);
      setTablePage(1);
      return;
    }
    const o = orders.find((x) => x.id === id);
    if (!o) return;
    form.setFieldsValue({ warehouseId: o.warehouseId, supplierId: o.supplierId });
    const nextEntries = {};
    for (const l of o.lines) {
      const remaining = l.quantity * l.factor - l.receivedBaseQuantity;
      if (remaining > 0) {
        nextEntries[`p-${l.productId}`] = {
          quantity: remaining,
          importPrice: Math.round((l.unitPrice / l.factor) * 100) / 100,
          salePrice: null,
          barcode: '',
          inputUnitId: undefined,
          manufactureDate: null,
          expiryDate: null,
        };
      }
    }
    setEntries(nextEntries);
    setOnlySelected(true);
    setTablePage(1);
  };

  const handleCreate = async (values) => {
    try {
      if (selectedRows.length === 0) {
        message.error('Vui lòng nhập số lượng (> 0) cho ít nhất 1 lô sản phẩm.');
        return;
      }

      const seenBarcodes = new Set();
      const rawDetails = [];
      for (const { product, lotNumber, isExtra, entry } of selectedRows) {
        const label = isExtra ? `${product.sku} - ${product.name} (Lô ${lotNumber})` : `${product.sku} - ${product.name}`;
        const barcode = (entry.barcode || '').trim();
        if (!barcode) {
          message.error(`Vui lòng nhập mã vạch lô cho "${label}".`);
          return;
        }
        const barcodeKey = barcode.toLowerCase();
        if (seenBarcodes.has(barcodeKey)) {
          message.error(`Mã vạch "${barcode}" đang bị trùng lặp trong cùng phiếu nhập.`);
          return;
        }
        seenBarcodes.add(barcodeKey);

        if (entry.importPrice == null || Number(entry.importPrice) < 0) {
          message.error(`Vui lòng nhập giá nhập hợp lệ cho "${label}".`);
          return;
        }
        if (entry.salePrice == null || Number(entry.salePrice) < 0) {
          message.error(`Vui lòng nhập giá bán hợp lệ cho "${label}".`);
          return;
        }
        if (product.requiresExpiryDate && !entry.expiryDate) {
          message.error(`Sản phẩm "${label}" thuộc loại bắt buộc nhập hạn sử dụng.`);
          return;
        }
        if (entry.manufactureDate && entry.expiryDate && !entry.expiryDate.isAfter(entry.manufactureDate, 'day')) {
          message.error(`Hạn sử dụng phải lớn hơn ngày sản xuất cho "${label}".`);
          return;
        }

        rawDetails.push({
          productId: product.id,
          barcode,
          inputUnitId: entry.inputUnitId,
          quantity: Number(entry.quantity),
          importPrice: Number(entry.importPrice),
          salePrice: Number(entry.salePrice),
          manufactureDate: entry.manufactureDate ? entry.manufactureDate.toISOString() : null,
          expiryDate: entry.expiryDate ? entry.expiryDate.toISOString() : null,
        });
      }

      const payload = {
        purchaseOrderId: values.purchaseOrderId || null,
        warehouseId: values.warehouseId,
        supplierId: values.supplierId,
        importDate: values.importDate ? values.importDate.toISOString() : null,
        dueDate: values.dueDate ? values.dueDate.toISOString() : null,
        paidAmount: values.paidAmount || 0,
        note: values.note,
        details: convertLines(rawDetails, (d) => d.productId, conversions, ['importPrice', 'salePrice']),
      };
      await client.post('/stockins', payload);
      message.success('Đã lưu phiếu nhập chờ duyệt.');
      setDraftVersion((v) => v + 1);
      setModalOpen(false);
      form.resetFields();
      setEntries({});
      setExtraRows([]);
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || err.message || 'Lỗi tạo phiếu nhập');
    }
  };

  const handleCancelVoucher = async (id) => {
    try {
      const { data } = await client.post(`/stockins/${id}/cancel`);
      message.success(data.message);
      loadData();
    } catch (err) {
      message.error(err.response?.data?.message || 'Không thể hủy phiếu');
    }
  };

  const handlePrintPdf = async (id, code) => {
    try {
      const res = await client.get(`/stockins/${id}/pdf`, { responseType: 'blob' });
      const href = URL.createObjectURL(res.data);
      const a = document.createElement('a');
      a.href = href;
      a.download = `${code}.pdf`;
      a.click();
      URL.revokeObjectURL(href);
    } catch {
      message.error('Lỗi tải PDF');
    }
  };

  const detailColumns = [
    { title: 'SKU', dataIndex: 'productSku', width: 85 },
    { title: 'Sản phẩm', dataIndex: 'productName' },
    { title: 'Mã lô', dataIndex: 'batchCode', width: 155 },
    { title: 'Mã vạch', dataIndex: 'barcode', width: 135 },
    { title: 'Ngày SX', dataIndex: 'manufactureDate', width: 100, render: (v) => v ? dayjs(v).format('DD/MM/YYYY') : '—' },
    { title: 'Hạn SD', dataIndex: 'expiryDate', width: 100, render: (v) => v ? dayjs(v).format('DD/MM/YYYY') : '—' },
    { title: 'SL', dataIndex: 'quantity', align: 'right', width: 70 },
    { title: 'Giá nhập', dataIndex: 'importPrice', align: 'right', render: formatCurrency },
    { title: 'Giá bán lô', dataIndex: 'salePrice', align: 'right', render: formatCurrency },
    { title: 'Thành tiền', dataIndex: 'totalPrice', align: 'right', render: formatCurrency },
  ];

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16, flexWrap: 'wrap', gap: 8 }}>
        <Title level={4} style={{ margin: 0 }}>Phiếu Nhập Kho (Theo Lô, Mã vạch & Giá lô)</Title>
        <Space>
          <Input.Search
            placeholder="Tìm mã phiếu, NCC..."
            value={search}
            onChange={(e) => { setSearch(e.target.value); if (!e.target.value) { setPage(1); setAppliedSearch(''); } }}
            onSearch={(v) => { setPage(1); setAppliedSearch(v.trim()); }}
            style={{ width: 220 }}
            allowClear
          />
          {canCreate && (
            <Button type="primary" icon={<PlusOutlined />} onClick={openCreateModal}>Tạo phiếu nhập</Button>
          )}
        </Space>
      </div>

      <PendingVouchers kind="PN" products={products} warehouses={warehouses} partners={suppliers}
        refreshKey={draftVersion} onChanged={loadData} />
      <h3 style={{ marginTop: 16 }}>Phiếu đã duyệt và đã hủy</h3>
      <Table
        dataSource={list}
        rowKey="id"
        pagination={buildTablePagination(page, pageSize, totalCount, (p, ps) => { setPage(p); setPageSize(ps); })}
        expandable={{
          expandedRowRender: (r) => (
            <Table
              dataSource={r.details}
              rowKey="id"
              pagination={false}
              size="small"
              columns={detailColumns}
            />
          ),
        }}
        columns={[
          { title: 'Mã phiếu', dataIndex: 'code', width: 170 },
          { title: 'Ngày nhập', dataIndex: 'importDate', render: (v) => dayjs(v).format('DD/MM/YYYY HH:mm') },
          { title: 'Kho nhập', dataIndex: 'warehouseName' },
          { title: 'Nhà cung cấp', dataIndex: 'supplierName' },
          { title: 'Tổng tiền', dataIndex: 'totalAmount', align: 'right', render: formatCurrency },
          {
            title: 'Trạng thái',
            dataIndex: 'status',
            render: (s) => <Tag color={s === 'Cancelled' ? 'default' : 'green'}>{s === 'Cancelled' ? 'Đã hủy' : 'Đã duyệt'}</Tag>,
          },
          {
            title: 'Còn nợ',
            dataIndex: 'remainingDebt',
            align: 'right',
            render: (v, r) => (
              <Tag color={r.isOverdue ? 'red' : v > 0 ? 'orange' : 'green'}>
                {formatCurrency(v)} {r.isOverdue ? '(Quá hạn)' : ''}
              </Tag>
            ),
          },
          {
            title: 'Thao tác',
            width: 200,
            render: (_, r) => (
              <Space>
                <Button size="small" icon={<EyeOutlined />} onClick={() => setDetailModal(r)}>Xem chi tiết</Button>
                <Button size="small" icon={<PrinterOutlined />} title="In phiếu PDF" onClick={() => handlePrintPdf(r.id, r.code)} />
                {canCancel && r.status !== 'Cancelled' && (
                  <Popconfirm title="Hủy phiếu nhập này và hoàn tồn kho?" onConfirm={() => handleCancelVoucher(r.id)}>
                    <Button size="small" danger icon={<StopOutlined />} title="Hủy phiếu" />
                  </Popconfirm>
                )}
              </Space>
            ),
          },
        ]}
      />

      <Modal
        title={`Chi tiết phiếu nhập ${detailModal?.code || ''}`}
        open={!!detailModal}
        onCancel={() => setDetailModal(null)}
        width={1020}
        footer={detailModal ? (
          <Space>
            <Button icon={<PrinterOutlined />} onClick={() => handlePrintPdf(detailModal.id, detailModal.code)}>In phiếu PDF</Button>
            <Button type="primary" onClick={() => setDetailModal(null)}>Đóng</Button>
          </Space>
        ) : null}
      >
        {detailModal && (
          <>
            <Descriptions bordered size="small" column={2} style={{ marginBottom: 12 }}>
              <Descriptions.Item label="Mã phiếu"><b>{detailModal.code}</b></Descriptions.Item>
              <Descriptions.Item label="Ngày nhập">{dayjs(detailModal.importDate).format('DD/MM/YYYY HH:mm')}</Descriptions.Item>
              <Descriptions.Item label="Kho nhập">{detailModal.warehouseName}</Descriptions.Item>
              <Descriptions.Item label="Nhà cung cấp">{detailModal.supplierName}</Descriptions.Item>
              <Descriptions.Item label="Tổng tiền"><b>{formatCurrency(detailModal.totalAmount)}</b></Descriptions.Item>
              <Descriptions.Item label="Còn nợ">{formatCurrency(detailModal.remainingDebt)}</Descriptions.Item>
              <Descriptions.Item label="Ghi chú" span={2}>{detailModal.note || '—'}</Descriptions.Item>
            </Descriptions>
            <Table dataSource={detailModal.details} rowKey="id" pagination={false} size="small" columns={detailColumns} scroll={{ x: 880 }} />
          </>
        )}
      </Modal>

      <Modal
        title="Lập Phiếu Nhập Kho (Nhập trực tiếp trên bảng — bấm + Lô nếu 1 SP có nhiều HSD/mã vạch)"
        open={modalOpen}
        onCancel={() => setModalOpen(false)}
        onOk={() => form.submit()}
        width={1240}
        okText={`Lưu phiếu nhập (${selectedRows.length} lô)`}
        cancelText="Hủy"
      >
        <Form form={form} layout="vertical" onFinish={handleCreate}>
          <Space style={{ width: '100%' }} size="middle" wrap>
            <Form.Item name="purchaseOrderId" label="Đơn mua hàng (tùy chọn)" style={{ width: 280 }}>
              <Select
                {...SEARCHABLE_SELECT_PROPS}
                allowClear
                placeholder="Chọn đơn để điền sẵn số lượng còn lại"
                options={orders.map((o) => ({ value: o.id, label: `${o.code} - ${o.supplierName}` }))}
                onChange={handleSelectPO}
              />
            </Form.Item>
            <Form.Item name="warehouseId" label="Kho nhập" rules={[{ required: true, message: 'Chọn kho nhập' }]} style={{ width: 220 }}>
              <Select {...SEARCHABLE_SELECT_PROPS} placeholder="Chọn kho nhập" options={warehouses.map((w) => ({ value: w.id, label: w.name }))} />
            </Form.Item>
            <Form.Item name="supplierId" label="Nhà cung cấp" rules={[{ required: true, message: 'Chọn nhà cung cấp' }]} style={{ width: 260 }}>
              <Select {...SEARCHABLE_SELECT_PROPS} placeholder="Chọn nhà cung cấp" options={suppliers.map((s) => ({ value: s.id, label: s.name }))} />
            </Form.Item>
            <Form.Item name="importDate" label="Ngày nhập" style={{ width: 190 }}>
              <DatePicker showTime format="DD/MM/YYYY HH:mm" style={{ width: '100%' }} />
            </Form.Item>
          </Space>

          <Divider orientation="left" style={{ margin: '8px 0 12px' }}>Bảng chọn sản phẩm & thông tin lô nhập</Divider>

          <div onKeyDown={preventTableEnterSubmit}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 10, flexWrap: 'wrap', gap: 8 }}>
              <Space wrap>
                <Input.Search
                  placeholder="Tìm nhanh sản phẩm (VD: hảo, SP001)..."
                  value={productSearch}
                  onChange={(e) => { setProductSearch(e.target.value); setTablePage(1); }}
                  style={{ width: 300 }}
                  allowClear
                />
                <Space size={6}>
                  <Switch checked={onlySelected} onChange={(v) => { setOnlySelected(v); setTablePage(1); }} />
                  <span>Chỉ xem dòng đã nhập ({selectedRows.length})</span>
                </Space>
              </Space>
              <Space size="middle">
                <Tag color="blue">Đã chọn: <b>{selectedRows.length}</b> lô</Tag>
                <Tag color="green">Tổng tiền dự kiến: <b>{formatCurrency(totalEstimatedAmount)}</b></Tag>
              </Space>
            </div>

            <Table
              dataSource={filteredRows}
              rowKey="rowKey"
              size="small"
              scroll={{ x: 1180 }}
              pagination={{
                current: tablePage,
                pageSize: tablePageSize,
                showSizeChanger: true,
                pageSizeOptions: ['5', '10', '20'],
                showTotal: (t) => `Tổng ${t} dòng (dữ liệu đã nhập được giữ khi tìm kiếm / chuyển trang)`,
                onChange: (p, ps) => { setTablePage(p); setTablePageSize(ps); },
              }}
              rowClassName={(row) => (entries[row.rowKey] && Number(entries[row.rowKey].quantity) > 0 ? 'ant-table-row-selected' : '')}
              columns={[
                {
                  title: 'SKU',
                  width: 85,
                  fixed: 'left',
                  render: (_, row) => row.isExtra ? <Tag color="purple">Lô {row.lotNumber}</Tag> : row.product.sku,
                },
                {
                  title: 'Sản phẩm',
                  width: 220,
                  fixed: 'left',
                  render: (_, row) => {
                    const p = row.product;
                    return (
                      <div>
                        <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 4 }}>
                          <span style={{ fontWeight: row.isExtra ? 400 : 500, color: row.isExtra ? '#595959' : undefined }}>
                            {p.name}
                          </span>
                          {!row.isExtra ? (
                            <Tooltip title="Thêm 1 dòng lô khác (khác HSD / mã vạch / giá) cho sản phẩm này">
                              <Button size="small" type="link" style={{ padding: '0 4px', height: 'auto', fontSize: 12 }} onClick={() => addExtraLot(p.id)}>
                                + Lô
                              </Button>
                            </Tooltip>
                          ) : (
                            <Tooltip title="Xóa dòng lô phụ này">
                              <Button size="small" type="text" danger icon={<DeleteOutlined />} onClick={() => removeExtraLot(row.rowKey)} />
                            </Tooltip>
                          )}
                        </div>
                        {p.requiresExpiryDate && !row.isExtra && (
                          <Tag color="volcano" style={{ fontSize: 11, marginTop: 2 }}>Bắt buộc HSD</Tag>
                        )}
                      </div>
                    );
                  },
                },
                {
                  title: 'ĐVT',
                  width: 120,
                  render: (_, row) => {
                    const p = row.product;
                    const alternatives = conversions.filter((c) => c.productId === p.id);
                    if (!alternatives.length) return <span>{p.unitName}</span>;
                    const entry = entries[row.rowKey] || {};
                    return (
                      <Select
                        {...SEARCHABLE_SELECT_PROPS}
                        size="small"
                        style={{ width: 112 }}
                        value={entry.inputUnitId || p.unitId}
                        options={[
                          { value: p.unitId, label: p.unitName },
                          ...alternatives.map((c) => ({ value: c.unitId, label: `${c.unitName} ×${c.factor}` })),
                        ]}
                        onChange={(uid) => changeEntryUnit(row.rowKey, p, uid)}
                      />
                    );
                  },
                },
                {
                  title: 'SL nhập',
                  width: 88,
                  render: (_, row) => (
                    <InputNumber
                      size="small"
                      min={0}
                      style={{ width: '100%' }}
                      placeholder="0"
                      value={entries[row.rowKey]?.quantity ?? null}
                      onChange={(v) => updateEntry(row.rowKey, { quantity: v })}
                    />
                  ),
                },
                {
                  title: 'Mã vạch lô (*)',
                  width: 170,
                  render: (_, row) => {
                    const p = row.product;
                    const suggested = row.isExtra
                      ? `${p.sku}-${dayjs().format('YYMMDD')}-L${row.lotNumber}`
                      : `${p.sku}-${dayjs().format('YYMMDD')}`;
                    return (
                      <Space.Compact size="small" style={{ width: '100%' }}>
                        <Input
                          placeholder="Nhập mã vạch"
                          status={entries[row.rowKey]?.quantity > 0 && !(entries[row.rowKey]?.barcode || '').trim() ? 'error' : undefined}
                          value={entries[row.rowKey]?.barcode || ''}
                          onChange={(e) => updateEntry(row.rowKey, { barcode: e.target.value })}
                        />
                        <Tooltip title={`Tạo nhanh mã vạch gợi ý (${suggested})`}>
                          <Button
                            icon={<ThunderboltOutlined />}
                            onClick={() => updateEntry(row.rowKey, { barcode: suggested })}
                          />
                        </Tooltip>
                      </Space.Compact>
                    );
                  },
                },
                {
                  title: 'Giá nhập (VNĐ)',
                  width: 120,
                  render: (_, row) => (
                    <InputNumber
                      {...CURRENCY_INPUT_PROPS}
                      size="small"
                      min={0}
                      status={entries[row.rowKey]?.quantity > 0 && entries[row.rowKey]?.importPrice == null ? 'error' : undefined}
                      style={{ width: '100%' }}
                      placeholder="0"
                      value={entries[row.rowKey]?.importPrice ?? null}
                      onChange={(v) => updateEntry(row.rowKey, { importPrice: v })}
                    />
                  ),
                },
                {
                  title: 'Giá bán (VNĐ)',
                  width: 120,
                  render: (_, row) => (
                    <InputNumber
                      {...CURRENCY_INPUT_PROPS}
                      size="small"
                      min={0}
                      status={entries[row.rowKey]?.quantity > 0 && entries[row.rowKey]?.salePrice == null ? 'error' : undefined}
                      style={{ width: '100%' }}
                      placeholder="0"
                      value={entries[row.rowKey]?.salePrice ?? null}
                      onChange={(v) => updateEntry(row.rowKey, { salePrice: v })}
                    />
                  ),
                },
                {
                  title: 'Ngày sản xuất',
                  width: 125,
                  render: (_, row) => (
                    <DatePicker
                      size="small"
                      format="DD/MM/YYYY"
                      placeholder="Chọn NSX"
                      style={{ width: '100%' }}
                      value={entries[row.rowKey]?.manufactureDate || null}
                      onChange={(d) => updateEntry(row.rowKey, { manufactureDate: d })}
                    />
                  ),
                },
                {
                  title: 'Hạn sử dụng',
                  width: 125,
                  render: (_, row) => (
                    <DatePicker
                      size="small"
                      format="DD/MM/YYYY"
                      placeholder={row.product.requiresExpiryDate ? 'Bắt buộc *' : 'Tùy chọn'}
                      status={entries[row.rowKey]?.quantity > 0 && row.product.requiresExpiryDate && !entries[row.rowKey]?.expiryDate ? 'error' : undefined}
                      style={{ width: '100%' }}
                      value={entries[row.rowKey]?.expiryDate || null}
                      onChange={(d) => updateEntry(row.rowKey, { expiryDate: d })}
                    />
                  ),
                },
                {
                  title: 'Thành tiền',
                  width: 110,
                  align: 'right',
                  render: (_, row) => {
                    const e = entries[row.rowKey];
                    const amt = Number(e?.quantity || 0) * Number(e?.importPrice || 0);
                    return amt > 0 ? <b>{formatCurrency(amt)}</b> : '—';
                  },
                },
              ]}
            />
          </div>

          <Space style={{ width: '100%', marginTop: 14 }} size="middle" wrap align="end">
            {canRecordPayment && (
              <Form.Item
                name="paidAmount"
                label={
                  <Space size={6}>
                    <span>Thanh toán ngay (VNĐ)</span>
                    {totalEstimatedAmount > 0 && (
                      <Button type="link" size="small" style={{ padding: 0, height: 'auto' }} onClick={() => form.setFieldValue('paidAmount', totalEstimatedAmount)}>
                        Trả đủ
                      </Button>
                    )}
                  </Space>
                }
                extra={totalEstimatedAmount > 0 ? `Còn nợ dự kiến: ${formatCurrency(Math.max(0, totalEstimatedAmount - Number(paidAmountWatch || 0)))}` : undefined}
              >
                <InputNumber {...CURRENCY_INPUT_PROPS} min={0} style={{ width: 210 }} />
              </Form.Item>
            )}
            <Form.Item name="dueDate" label="Hạn thanh toán công nợ">
              <DatePicker format="DD/MM/YYYY" style={{ width: 200 }} />
            </Form.Item>
            <Form.Item name="note" label="Ghi chú" style={{ width: 340 }}>
              <Input placeholder="Ghi chú phiếu nhập..." />
            </Form.Item>
          </Space>
        </Form>
      </Modal>
    </div>
  );
}
