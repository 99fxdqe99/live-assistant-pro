// ==UserScript==
// @name         抖音直播公屏零错字直推助手 (LiveAssistantPro 8769)
// @namespace    http://127.0.0.1:8769/
// @version      1.0
// @description  直接读取抖音网页版(live.douyin.com)或本地测试页的公屏/进房/礼物原字，推送到 LiveAssistantPro 8769 接口，100% 零 OCR 错字
// @match        https://live.douyin.com/*
// @match        http://127.0.0.1:*/*
// @match        http://localhost:*/*
// @match        file:///*
// @grant        GM_xmlhttpRequest
// @connect      127.0.0.1
// @connect      localhost
// ==/UserScript==

(function () {
  'use strict';
  const API_BASE = 'http://127.0.0.1:8769';
  const seen = new Map(); // key -> timestamp
  let pushedCount = 0;
  let online = false;

  function postJson(path, payload) {
    const body = JSON.stringify(payload);
    if (typeof GM_xmlhttpRequest === 'function') {
      GM_xmlhttpRequest({
        method: 'POST',
        url: API_BASE + path,
        headers: { 'Content-Type': 'application/json' },
        data: body,
        onload: function (res) {
          online = res.status >= 200 && res.status < 300;
          updateBadge();
        },
        onerror: function () {
          online = false;
          updateBadge();
        }
      });
    } else {
      fetch(API_BASE + path, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: body
      }).then(r => {
        online = r.ok;
        updateBadge();
      }).catch(() => {
        online = false;
        updateBadge();
      });
    }
  }

  function pingStatus() {
    if (typeof GM_xmlhttpRequest === 'function') {
      GM_xmlhttpRequest({
        method: 'GET',
        url: API_BASE + '/status',
        onload: function (res) { online = res.status >= 200 && res.status < 300; updateBadge(); },
        onerror: function () { online = false; updateBadge(); }
      });
    } else {
      fetch(API_BASE + '/status').then(r => { online = r.ok; updateBadge(); }).catch(() => { online = false; updateBadge(); });
    }
  }

  let badgeEl = null;
  function updateBadge() {
    if (!badgeEl && document.body) {
      badgeEl = document.createElement('div');
      badgeEl.style.cssText = 'position:fixed;top:12px;right:12px;z-index:2147483647;padding:6px 10px;border-radius:8px;font:12px/1.4 "Microsoft YaHei",sans-serif;color:#fff;background:rgba(0,0,0,0.75);pointer-events:none;box-shadow:0 2px 8px rgba(0,0,0,0.3);';
      document.body.appendChild(badgeEl);
    }
    if (badgeEl) {
      badgeEl.textContent = (online ? '🟢 直推8769已连' : '🔴 8769未启动') + ' · 已推 ' + pushedCount + ' 条';
    }
  }

  function cleanText(raw) {
    return (raw || '').replace(/\s+/g, ' ').trim();
  }

  function shouldSkip(text) {
    if (!text || text.length < 2 || text.length > 140) return true;
    if (/^(说点什么|发送|点赞|关注|礼物|分享|更多|欢迎来到直播间|系统提示)/.test(text)) return true;
    return false;
  }

  function dispatchLine(text) {
    const clean = cleanText(text);
    if (shouldSkip(clean)) return;
    const now = Date.now();
    const prev = seen.get(clean);
    if (prev && now - prev < 4000) return;
    seen.set(clean, now);
    if (seen.size > 600) {
      for (const [k, t] of seen) {
        if (now - t > 60000) seen.delete(k);
      }
    }
    pushedCount++;
    if (/(?:送出了|赠送了|送出|赠送|送了)\s*\S+/.test(clean)) {
      postJson('/feed/gift', { text: clean });
    } else {
      postJson('/feed/chat', { text: clean });
    }
    updateBadge();
  }

  function extractFromNode(node) {
    if (!node || node.nodeType !== 1) return;
    const cls = (node.className || '').toString();
    const isChatItem =
      node.matches?.('[data-e2e="chat-item"], .webcast-chatroom___item, [class*="chatroom___item"], [class*="danmaku-item"], [class*="chat-item"], [class*="msg-item"]') ||
      /chatroom___item|chat-item|danmaku-item|msg-item/i.test(cls);
    if (isChatItem) {
      dispatchLine(node.innerText || node.textContent);
      return;
    }
    const items = node.querySelectorAll?.('[data-e2e="chat-item"], .webcast-chatroom___item, [class*="chatroom___item"], [class*="danmaku-item"], [class*="chat-item"], [class*="msg-item"]');
    if (items && items.length) {
      items.forEach(el => dispatchLine(el.innerText || el.textContent));
    }
  }

  function startObserver() {
    pingStatus();
    setInterval(pingStatus, 5000);
    const observer = new MutationObserver(mutations => {
      for (const m of mutations) {
        for (const n of m.addedNodes) extractFromNode(n);
      }
    });
    observer.observe(document.documentElement || document.body, { childList: true, subtree: true });
    updateBadge();
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', startObserver);
  } else {
    startObserver();
  }
})();
