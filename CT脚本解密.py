# 你在看什么东西！
# -*- coding: utf-8 -*-

import sys
import os
import zlib

def decrypt_ce_trainer(data):
    data = bytearray(data)
    for j in range(2, len(data)):
        data[j] ^= data[j - 2]
    for j in reversed(range(0, len(data) - 1)):
        data[j] ^= data[j + 1]
    key = 0xCE
    for j in range(len(data)):
        data[j] ^= key
        key = (key + 1) & 0xFF
    return bytes(data)

def decompress(data):
    if data[:5] == b'CHEAT':
        print("  [+] 检测到 'CHEAT' 头 (新格式)")
        try:
            decompressed = zlib.decompress(data[5:], -zlib.MAX_WBITS)
            if len(decompressed) > 4:
                return decompressed[4:]
            return decompressed
        except Exception as e:
            print(f"  [-] 旧格式解压失败: {e}")
        try:
            import struct
            compressed_size = struct.unpack_from('<I', data, 5)[0]
            print(f"  [+] 读取到压缩大小: {compressed_size} bytes")
            compressed_data = data[9:9+compressed_size]
            decompressed = zlib.decompress(compressed_data, -zlib.MAX_WBITS)
            return decompressed[4:] if len(decompressed) > 4 else decompressed
        except Exception as e:
            print(f"  [-] 新格式解压失败: {e}")
    print("  [?] 没有 'CHEAT' 头，尝试直接解压...")
    try:
        return zlib.decompress(data)
    except:
        pass
    try:
        return zlib.decompress(data, -15)
    except:
        pass
    try:
        return zlib.decompress(data[4:], -15)
    except:
        pass
    return None

def main():
    if len(sys.argv) < 2:
        print("用法: python ce_decrypt.py <文件.ct 或 .cetrainer>")
        sys.exit(1)
    filepath = sys.argv[1]
    if not os.path.exists(filepath):
        print(f"错误: 文件不存在: {filepath}")
        sys.exit(1)
    with open(filepath, 'rb') as f:
        raw_data = f.read()
    print(f"[文件] {filepath}")
    print(f"[大小] {len(raw_data):,} bytes")
    print()
    print("[1/2] 执行 3-way XOR 解密...")
    decrypted = decrypt_ce_trainer(raw_data)
    print(f"  [+] XOR 解密完成 ({len(decrypted):,} bytes)")
    header = decrypted[:5]
    print(f"  [+] 解密后文件头: {header!r} (hex: {header.hex()})")
    print()
    print("[2/2] 尝试解压...")
    result = decompress(decrypted)
    if result is None:
        print("[-] 所有解压方式均失败")
        print("[-] 可能原因:")
        print("    1. 文件不是 CE 标准保护格式")
        print("    2. 使用了新版/自定义加密")
        print("    3. 文件已损坏")
        sys.exit(1)
    out_name = os.path.splitext(filepath)[0] + "_decrypted.xml"
    with open(out_name, 'wb') as f:
        f.write(result)
    print()
    print(f"[✓] 解密成功! 已保存: {out_name}")
    print(f"    原始大小: {len(raw_data):,} bytes")
    print(f"    解密大小: {len(decrypted):,} bytes")
    print(f"    解压大小: {len(result):,} bytes")


if __name__ == '__main__':
    main()
