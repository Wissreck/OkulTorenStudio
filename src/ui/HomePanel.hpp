#pragma once

#include <QLabel>
#include <QListWidget>
#include <QStringList>
#include <QWidget>

namespace OkulToren {

class HomePanel : public QWidget {
    Q_OBJECT
public:
    explicit HomePanel(QWidget* parent = nullptr);

    void setRecentFiles(const QStringList& paths);

signals:
    void openExternalFileRequested();
    void openProjectRequested();
    void openRecentFileRequested(const QString& filePath);
    void clearRecentFilesRequested();

    void newPresentationRequested();
    void newPosterA4Requested();
    void newPhotoEditorRequested();
    void newMediaDownloaderRequested();
    void newBellScheduleRequested();
    void newTimetableRequested();
    void newPetitionRequested();
    void newExamSeatingRequested();
    void newDutyRosterRequested();
    void newQrCodeRequested();

private:
    QListWidget* m_recentList = nullptr;
    QLabel* m_recentEmptyLabel = nullptr;
};

} // namespace OkulToren
