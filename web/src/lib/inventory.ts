import type { WarehouseNode } from "./api/client";

export type StoreOption = { id: string; code: string; name: string };
export type BinOption = { id: string; code: string; name: string; storeId: string; storeCode: string; storeName: string };

export function flattenLocations(warehouses: WarehouseNode[] | undefined): { stores: StoreOption[]; bins: BinOption[] } {
  const stores: StoreOption[] = [];
  const bins: BinOption[] = [];
  for (const warehouse of warehouses ?? []) {
    for (const store of warehouse.stores ?? []) {
      stores.push({ id: store.id, code: store.code, name: store.name });
      for (const bin of store.bins ?? []) {
        bins.push({ id: bin.id, code: bin.code, name: bin.name, storeId: store.id, storeCode: store.code, storeName: store.name });
      }
    }
  }
  return { stores, bins };
}
