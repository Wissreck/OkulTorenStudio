#pragma once

#include "tools/MediaDownloadEngine.hpp"

#include <QComboBox>
#include <QLabel>
#include <QLineEdit>
#include <QListWidget>
#include <QPlainTextEdit>
#include <QProgressBar>
#include <QPushButton>
#include <QWidget>

namespace OkulToren {

class MediaDownloaderPanel : public QWidget {
    Q_OBJECT
public:
    explicit MediaDownloaderPanel(QWidget* parent = nullptr);

private slots:
    void refreshEngineStatus();
    void onPasteUrl();
    void onFetchInfo();
    void onFormatChanged(int index);
    void onBrowseOutputDir();
    void onOpenOutputDir();
    void onStartOrCancelDownload();

private:
    void setBusyUi(bool busy);

    MediaDownloadEngine* m_engine = nullptr;

    QLabel* m_lblYtDlpStatus = nullptr;
    QLabel* m_lblJsStatus = nullptr;
    QLabel* m_lblFfmpegStatus = nullptr;
    QPushButton* m_btnInstallYtDlp = nullptr;
    QPushButton* m_btnInstallFfmpeg = nullptr;

    QLineEdit* m_urlEdit = nullptr;
    QPushButton* m_btnFetchInfo = nullptr;
    QLabel* m_infoLabel = nullptr;

    QComboBox* m_formatCombo = nullptr;
    QComboBox* m_qualityCombo = nullptr;
    QLineEdit* m_outDirEdit = nullptr;

    QPushButton* m_btnDownload = nullptr;
    QProgressBar* m_progressBar = nullptr;
    QLabel* m_progressLabel = nullptr;

    QListWidget* m_historyList = nullptr;
    QPlainTextEdit* m_logEdit = nullptr;
};

} // namespace OkulToren
