import { useEffect, useState } from 'react';
import { Input, Table, Select, Space, Tag, Typography } from 'antd';
import dayjs from 'dayjs';
import client, { DEFAULT_PAGE_SIZE, buildTablePagination } from '../api/client';
import { SEARCHABLE_SELECT_PROPS } from '../utils/search';

const { Title } = Typography;

export default function StockCardPage() {
  const [entries, setEntries] = useState([]);
  const [totalCount, setTotalCount] = useState(0);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(DEFAULT_PAGE_SIZE);
  const [search, setSearch] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');
  const [warehouses, setWarehouses] = useState([]);
  const [products, setProducts] = useState([]);
  const [warehouseId, setWarehouseId] = useState(null);
  const [productId, setProductId] = useState(null);

  useEffect(() => {
    Promise.all([client.get('/warehouses/options'), client.get('/products/options')]).then(([w, p]) => {
      setWarehouses(w.data);
      setProducts(p.data);
    });
  }, []);

  useEffect(() => {
    client.get('/stockcard', {
      params: {
        warehouseId: warehouseId || undefined,
        productId: productId || undefined,
        search: appliedSearch || undefined,
        page,
        pageSize,
      },
    }).then((res) => {
      setEntries(res.data.items);
      setTotalCount(res.data.totalCount);
    });
  }, [warehouseId, productId, appliedSearch, page, pageSize]);

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16, flexWrap: 'wrap', gap: 8 }}>
        <Title level={4} style={{ margin: 0 }}>Thẻ kho (Lịch sử biến động theo Lô)</Title>
        <Space wrap>
          <Input.Search
            placeholder="Tìm chứng từ, mã lô, SP..."
            value={search}
            onChange={(e) => { setSearch(e.target.value); if (!e.target.value) { setPage(1); setAppliedSearch(''); } }}
            onSearch={(v) => { setPage(1); setAppliedSearch(v.trim()); }}
            style={{ width: 220 }}
            allowClear
          />
          <Select {...SEARCHABLE_SELECT_PROPS} placeholder="Tất cả kho" allowClear style={{ width: 180 }} value={warehouseId} onChange={(v) => { setPage(1); setWarehouseId(v); }}
            options={warehouses.map((w) => ({ value: w.id, label: w.name }))} />
          <Select {...SEARCHABLE_SELECT_PROPS} placeholder="Tất cả sản phẩm" allowClear style={{ width: 280 }} value={productId} onChange={(v) => { setPage(1); setProductId(v); }}
            options={products.map((p) => ({ value: p.id, label: `${p.sku} - ${p.name}` }))} />
        </Space>
      </div>

      <Table
        dataSource={entries}
        rowKey="id"
        pagination={buildTablePagination(page, pageSize, totalCount, (p, ps) => { setPage(p); setPageSize(ps); })}
        columns={[
          { title: 'Thời gian', dataIndex: 'createdAt', width: 145, render: (v) => dayjs(v).format('DD/MM/YYYY HH:mm') },
          { title: 'Kho', dataIndex: 'warehouseName', width: 120 },
          { title: 'SKU', dataIndex: 'productSku', width: 80 },
          { title: 'Sản phẩm', dataIndex: 'productName' },
          { title: 'Mã lô', dataIndex: 'batchCode', width: 140 },
          { title: 'Mã vạch', dataIndex: 'barcode', width: 140 },
          {
            title: 'Loại GD',
            dataIndex: 'transactionType',
            width: 115,
            render: (t) => {
              const map = {
                IN: { color: 'green', label: 'Nhập kho' },
                OUT: { color: 'volcano', label: 'Xuất kho' },
                ADJUST: { color: 'blue', label: 'Kiểm kê' },
                TRANSFER_IN: { color: 'cyan', label: 'Nhận chuyển' },
                TRANSFER_OUT: { color: 'purple', label: 'Chuyển đi' },
                CANCEL_IN: { color: 'default', label: 'Hủy nhập' },
                CANCEL_OUT: { color: 'gold', label: 'Hủy xuất' },
                SALES_RETURN: { color: 'geekblue', label: 'Khách trả' },
                PURCHASE_RETURN: { color: 'magenta', label: 'Trả NCC' },
              };
              const info = map[t] || { color: 'default', label: t };
              return <Tag color={info.color}>{info.label}</Tag>;
            },
          },
          { title: 'Mã chứng từ', dataIndex: 'referenceCode', width: 150 },
          {
            title: 'Biến động',
            dataIndex: 'quantityChange',
            align: 'right',
            render: (v) => <b style={{ color: v >= 0 ? '#3f8600' : '#cf1322' }}>{v > 0 ? `+${v}` : v}</b>,
          },
          { title: 'Tồn lô sau GD', dataIndex: 'balanceAfter', align: 'right' },
        ]}
      />
    </div>
  );
}
